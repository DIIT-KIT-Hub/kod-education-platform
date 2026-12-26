using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Commands.ResendInvitation;
using ODC.Modules.Documents.Documents.External.Commands.RevokeInvitation;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.EventHandlers;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Documents.UnitTests.External;

/// <summary>
/// The reminders of a deadline to a person without an account: when they go, what they say, the limits they count against, and that
/// nobody is reminded once the invitation asks nothing of them any more. The documents are sent on the 21st of October.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ExternalReminderTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The address of the invited person.
    /// </summary>
    private const string Email = "partner@example.com";

    /// <summary>
    /// The invited person.
    /// </summary>
    private static readonly Invitee Partner = new("Партнер Павло", Email, "3000011113", null);

    [Fact]
    public async Task An_invited_person_is_reminded_ahead_on_the_last_day_and_then_daily_up_to_the_limit()
    {
        await SendAsync(2);
        Assert.Empty(await RemindAsync());

        At(22, 7);
        Assert.Empty(await RemindAsync());
        for (var day = 22; day < 29; day++)
        {
            At(day, 9);
            Assert.Single(await RemindAsync());
            Assert.Empty(await RemindAsync());
        }

        // The last day was the 23rd: five reminders after it.
        At(29, 9);
        Assert.Empty(await RemindAsync());
    }

    [Fact]
    public async Task A_reminder_names_the_day_and_never_the_document_nor_a_code()
    {
        await SendAsync(1);
        var hash = (await InvitationAsync()).CodeHash;
        At(22, 9);
        await DeliverAsync(await RemindAsync());

        var letters = Letters();
        Assert.Equal(2, letters.Count);
        var text = letters[1].Subject + letters[1].Text + letters[1].Html;
        Assert.Contains("22.10.2026", text, StringComparison.Ordinal);
        Assert.DoesNotContain("відпустки", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/sign#", text, StringComparison.Ordinal);
        var code = letters[0].Text[(letters[0].Text.IndexOf("/sign#", StringComparison.Ordinal) + "/sign#".Length)..].Split('\n')[0].Trim();
        Assert.DoesNotContain(code, text, StringComparison.Ordinal);

        // The code of the invitation still opens it.
        Assert.Equal((hash, ExternalInvitationState.Pending, 1), ((await InvitationAsync()).CodeHash, (await InvitationAsync()).State, (await InvitationAsync()).LettersOfDay));
    }

    [Fact]
    public async Task What_changed_before_the_delivery_reminds_nobody()
    {
        var id = await SendAsync(1);
        At(22, 9);
        var due = await RemindAsync();
        var invitation = await InvitationAsync();

        // The day is over; then the deadline is another one; then the invitation is taken back.
        At(23, 9);
        await DeliverAsync(due);
        At(22, 10);
        var card = await GetAsync(World.AuthorA, id);
        Assert.True((await Member(World.AuthorA).SendAsync(new MoveDeadlineCommand(id, new DateOnly(2026, 10, 27), "Причина", card.SubmittedAt!.Value, 1))).IsSuccess);
        await DeliverAsync(due);
        Assert.Single(Letters());

        At(26, 9);
        due = await RemindAsync();
        Assert.Single(due);
        Assert.True((await Member(World.AuthorA).SendAsync(new RevokeInvitationCommand(id, invitation.Id))).IsSuccess);
        await DeliverAsync(due);
        At(27, 9);
        Assert.Empty(await RemindAsync());
        Assert.Single(Letters());
    }

    [Fact]
    public async Task A_new_letter_with_a_code_is_the_reminder_of_its_day()
    {
        var id = await SendAsync(1);
        At(22, 9);
        Assert.True((await Member(World.AuthorA).SendAsync(new ResendInvitationCommand(id, (await InvitationAsync()).Id))).IsSuccess);

        Assert.Empty(await RemindAsync());
        At(23, 9);
        Assert.Single(await RemindAsync());
    }

    [Fact]
    public async Task Reminders_count_among_the_letters_of_the_author_and_the_organization()
    {
        await SendAsync(1);
        await SendAsync(1);
        At(22, 9);
        World.ExternalLimits.ExternalInvitations = 1;
        Assert.Single(await RemindAsync());
        Assert.Empty(await RemindAsync());

        World.ExternalLimits.ExternalInvitations = 50;
        World.ExternalSigning.InvitationsPerOrganizationPerDay = 1;
        Assert.Empty(await RemindAsync());
        World.ExternalSigning.InvitationsPerOrganizationPerDay = 500;
        Assert.Single(await RemindAsync());

        World.ExternalSigning.Enabled = false;
        At(23, 9);
        Assert.Empty(await RemindAsync());
    }

    /// <summary>
    /// Sets the clock to an hour of October 2026 in Kyiv.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="hour">The hour.</param>
    private void At(int day, int hour) => World.Clock.Now = new DateTimeOffset(2026, 10, day, hour, 30, 0, TimeSpan.FromHours(day < 25 ? 3 : 2)).ToUniversalTime();

    /// <summary>
    /// Sends a document of author A to the invited person alone and sends the invitation, as the outbox does.
    /// </summary>
    /// <param name="days">The deadline of the stage in days.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> SendAsync(int days)
    {
        var stage = new RouteStage([new RouteParticipant(Guid.Empty, ParticipantRole.Sign, Invitee: Partner)]) { DaysLimit = days };
        var id = (await Member(World.AuthorA).SendAsync(Create([], submit: true) with { Stages = [stage] })).Ok();
        await Server().Get<ExternalInvitations>().SettleAsync(id, Token);
        return id;
    }

    /// <summary>
    /// The services of the server's own work.
    /// </summary>
    /// <returns>The services.</returns>
    private DocumentWorld.Session Server()
    {
        Dated.ChangeTracker.Clear();
        return World.As(null, Dated, new HashSet<string>(StringComparer.Ordinal), OrganizationAccess.Anonymous);
    }

    /// <summary>
    /// The newest invitation.
    /// </summary>
    /// <returns>The invitation.</returns>
    private async Task<ExternalInvitation> InvitationAsync()
    {
        await using var db = World.OpenContext();
        return await db.Set<ExternalInvitation>().AsNoTracking().OrderByDescending(static i => i.CreatedAt).FirstAsync(Token);
    }

    /// <summary>
    /// The letters to the invited person.
    /// </summary>
    /// <returns>The letters, oldest first.</returns>
    private List<EmailMessage> Letters() => World.World.Emails.Sent.FindAll(static m => m.To == Email);

    /// <summary>
    /// Runs a round on a context of its own.
    /// </summary>
    /// <returns>The events it raised.</returns>
    private async Task<IReadOnlyList<ExternalSignerDeadlineDue>> RemindAsync()
    {
        await using var db = World.OpenContext();
        var events = new DomainEvents();
        var reminders = new ExternalReminders(db, events, World.World.Emails, Options.Create(new DeadlineOptions()), Options.Create(World.ExternalSigning), Options.Create(World.ExternalLimits), World.Clock);
        var reminded = await reminders.RunAsync(Token);
        List<ExternalSignerDeadlineDue> raised = [.. events.TakeIntegrationEvents().OfType<ExternalSignerDeadlineDue>()];
        Assert.Equal(reminded, raised.Count);
        return raised;
    }

    /// <summary>
    /// Delivers the events, as the outbox does.
    /// </summary>
    /// <param name="events">The events.</param>
    /// <returns>A task.</returns>
    private async Task DeliverAsync(IReadOnlyList<ExternalSignerDeadlineDue> events)
    {
        foreach (var due in events)
        {
            var reaction = Server().Get<IEnumerable<IDomainEventHandler<ExternalSignerDeadlineDue>>>().OfType<RemindersOfInvitedSigners>().Single();
            await reaction.HandleAsync(due, Token);
        }
    }
}
