using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Events;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The outbox of the running cabinet: messages no request delivered (the process stopped right after the save) are
/// delivered by the background dispatcher, each in the scope of the organization whose database holds it, and their
/// reactions take effect (a guest's participation is written after all).
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class OutboxDeliveryTests(OdcApplication app)
{
    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Messages_left_in_the_outboxes_of_two_organizations_are_delivered_there_by_the_dispatcher()
    {
        app.RequireServer();
        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        var scopes = app.Services.GetRequiredService<OrganizationScopes>();
        var org = (await registry.FindByCodeAsync("ORG", Token))!;
        var fund = (await registry.FindByCodeAsync("FUND", Token))!;
        var before = app.Services.GetRequiredService<TimeProvider>().GetUtcNow() - OutboxMessage.Grace;

        // A person of the fund admitted to the first organization, and the request stopped before its delivery: the
        // participation (master) is missing.
        var guest = await app.InScopeAsync(async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            var id = await master.Users.Where(static u => u.Email == Demo.FundEmployee).Select(static u => u.Id).SingleAsync(Token);
            await master.Participations.Where(p => p.UserId == id && p.OrganizationId == org.Id).ExecuteDeleteAsync(Token);
            return id;
        });

        var admitted = await WriteAsync(scopes, org, new GuestsAdmitted(org.Id, [guest]), before);
        var left = await WriteAsync(scopes, fund, new LeftOrganization(Guid.NewGuid()), before);

        await Eventually.UntilAsync(
            async () => await ProcessedAsync(scopes, org, admitted) && await ProcessedAsync(scopes, fund, left),
            TimeSpan.FromSeconds(30),
            "The dispatcher delivered the messages of both organizations");

        Assert.True(await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().Participations.AnyAsync(p => p.UserId == guest && p.OrganizationId == org.Id, Token)));

        // Each reaction ran in its organization: the chats of the fund were searched in the fund's database.
        Assert.Contains(await HandlersAsync(scopes, org, admitted), static h => h.EndsWith(".GuestAdmission", StringComparison.Ordinal));
        Assert.Contains(await HandlersAsync(scopes, fund, left), static h => h.EndsWith(".ChatOffboarding", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_request_event_left_in_the_master_outbox_is_delivered_and_keeps_no_organization_waiting()
    {
        app.RequireServer();
        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        var scopes = app.Services.GetRequiredService<OrganizationScopes>();
        var fund = (await registry.FindByCodeAsync("FUND", Token))!;
        var before = app.Services.GetRequiredService<TimeProvider>().GetUtcNow() - OutboxMessage.Grace;

        // A request to the support whose delivery never happened (the page was closed): its reactions need the
        // organizations of the people they notify, while the master database's round has none.
        var submitted = await app.InScopeAsync(async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            var message = IntegrationEvents.ToMessage(new TicketSubmitted(Guid.NewGuid(), Guid.NewGuid(), "Не працює принтер"), before);
            master.Add(message);
            await master.SaveChangesAsync(Token);
            return message.Id;
        });
        var control = await WriteAsync(scopes, fund, new LeftOrganization(Guid.NewGuid()), before);

        await Eventually.UntilAsync(
            async () => await ProcessedAsync(scopes, fund, control)
                && await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().Set<OutboxMessage>().AnyAsync(m => m.Id == submitted && m.ProcessedAt != null, Token)),
            TimeSpan.FromSeconds(30),
            "The dispatcher delivered the master's message and the fund's");

        var handlers = await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().Set<InboxMessage>().Where(i => i.MessageId == submitted).Select(static i => i.Handler).ToListAsync(Token));
        Assert.Contains(handlers, static h => h.EndsWith(".TicketNotifications", StringComparison.Ordinal));
    }

    /// <summary>
    /// Writes a message into an organization's outbox as a request would have, without delivering it.
    /// </summary>
    /// <param name="scopes">Runs work in an organization.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="integrationEvent">The event.</param>
    /// <param name="occurredAt">When it was written.</param>
    /// <returns>The message's identifier.</returns>
    private static Task<Guid> WriteAsync(OrganizationScopes scopes, Organization organization, IIntegrationEvent integrationEvent, DateTimeOffset occurredAt)
        => scopes.RunAsync(organization, async services =>
        {
            var db = services.GetRequiredService<OrganizationDbContext>();
            var message = IntegrationEvents.ToMessage(integrationEvent, occurredAt);
            db.Add(message);
            await db.SaveChangesAsync(Token);
            return message.Id;
        });

    /// <summary>
    /// Tells whether a message of an organization's outbox was delivered.
    /// </summary>
    /// <param name="scopes">Runs work in an organization.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="id">The message.</param>
    /// <returns><see langword="true"/> when every handler had it.</returns>
    private static Task<bool> ProcessedAsync(OrganizationScopes scopes, Organization organization, Guid id)
        => scopes.RunAsync(organization, services => services.GetRequiredService<OrganizationDbContext>().Set<OutboxMessage>().AnyAsync(m => m.Id == id && m.ProcessedAt != null, Token));

    /// <summary>
    /// Lists the handlers that had a message of an organization's outbox.
    /// </summary>
    /// <param name="scopes">Runs work in an organization.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="id">The message.</param>
    /// <returns>The handlers' type names.</returns>
    private static Task<List<string>> HandlersAsync(OrganizationScopes scopes, Organization organization, Guid id)
        => scopes.RunAsync(organization, services => services.GetRequiredService<OrganizationDbContext>().Set<InboxMessage>().Where(i => i.MessageId == id).Select(static i => i.Handler).ToListAsync(Token));
}
