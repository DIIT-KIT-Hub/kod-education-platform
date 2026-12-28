using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Integrations.ApiKeys.Commands.CreateApiKey;
using ODC.Modules.Integrations.ApiKeys.Commands.RevokeApiKey;
using ODC.Modules.Integrations.ApiKeys.Commands.RevokeMemberApiKey;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Queries.ListAllApiKeys;
using ODC.Modules.Integrations.ApiKeys.Queries.ListApiKeys;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.UnitTests.ApiKeys;

/// <summary>
/// The rules of making, listing and ending API keys, through the real pipeline.
/// </summary>
public sealed class ApiKeySliceTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The scopes most keys of the tests have.
    /// </summary>
    private static readonly string[] Reading = [Permissions.Documents.View];

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 24, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The audit trail.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The organizations and people.
    /// </summary>
    private readonly TwoOrganizations _cabinet;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApiKeySliceTests"/> class.
    /// </summary>
    /// <param name="database">The databases.</param>
    public ApiKeySliceTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _cabinet = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _cabinet.Dispose();

    [Fact]
    public async Task A_key_is_shown_once_kept_as_a_hash_audited_and_told_of_without_its_secret()
    {
        var me = User(_cabinet.EmployeeA, Permissions.Integrations.Use, Permissions.Documents.View);

        var created = (await me.SendAsync(new CreateApiKeyCommand("1С", Reading, 30))).Ok();

        var key = await _cabinet.Master.Set<ApiKey>().AsNoTracking().SingleAsync(Token);
        Assert.Equal((created.Id, _cabinet.EmployeeA.Id, _cabinet.A.Id), (key.Id, key.UserId, key.OrganizationId));
        Assert.Equal(_time.GetUtcNow().AddDays(30), key.ExpiresAt);
        Assert.Equal(ApiKeyToken.Read(created.Token)!.Value.SecretHash, key.SecretHash);
        Assert.Equal([AuditActions.ApiKeyCreated], _audit.Actions());
        var secret = created.Token[^43..];
        Assert.DoesNotContain(secret, _audit.Entries[0].Details!, StringComparison.Ordinal);
        var message = Assert.Single(_cabinet.Emails.Sent);
        Assert.DoesNotContain(secret, message.Html + message.Text, StringComparison.Ordinal);
        var listed = Assert.Single(await me.SendAsync(new ListApiKeysQuery()));
        Assert.Equal(created.Id, listed.Id);
    }

    [Fact]
    public async Task A_key_gets_no_scope_its_owner_lacks_and_none_outside_the_list()
    {
        var me = User(_cabinet.EmployeeA, Permissions.Integrations.Use, Permissions.Documents.View, Permissions.Documents.Create, Permissions.Users.Manage, Permissions.Administration.AllOrganizations);

        foreach (var scopes in new string[][] { [], [Permissions.Documents.Manage, Permissions.Documents.View], [Permissions.Users.Manage], [Permissions.Administration.AllOrganizations], [Permissions.Documents.Create], [ApiKeyScopes.Mcp] })
        {
            Assert.Equal(CreateApiKeyHandler.ScopeCode, (await me.SendAsync(new CreateApiKeyCommand("Ключ", scopes, 30))).Error?.Code);
        }

        Assert.False(await _cabinet.Master.Set<ApiKey>().AnyAsync(Token));
    }

    [Fact]
    public async Task The_lifetime_and_the_number_of_keys_have_a_limit()
    {
        var me = User(_cabinet.EmployeeA, Permissions.Integrations.Use, Permissions.Documents.View);
        Assert.Equal(CreateApiKeyHandler.LifetimeCode, (await me.SendAsync(new CreateApiKeyCommand("Ключ", Reading, 366))).Error?.Code);

        for (var i = 0; i < 10; i++)
        {
            (await me.SendAsync(new CreateApiKeyCommand($"Ключ {i}", Reading, 1))).Ok();
        }

        Assert.Equal(CreateApiKeyHandler.LimitCode, (await me.SendAsync(new CreateApiKeyCommand("Ще один", Reading, 1))).Error?.Code);

        // An expired one takes no place.
        _time.Advance(TimeSpan.FromDays(2));
        (await me.SendAsync(new CreateApiKeyCommand("Ще один", Reading, 1))).Ok();
    }

    [Fact]
    public async Task Without_the_permission_or_a_fresh_confirmation_nobody_creates_a_key()
    {
        Assert.Equal(ErrorType.Forbidden, (await User(_cabinet.EmployeeA, Permissions.Documents.View).SendAsync(new CreateApiKeyCommand("Ключ", Reading, 1))).Error?.Type);
        var unconfirmed = _cabinet.As(_cabinet.EmployeeA, [Permissions.Integrations.Use, Permissions.Documents.View], services =>
        {
            Configure(services);
            services.AddSingleton<ODC.Platform.Shared.Identity.IStepUp>(new ScriptedStepUp { Confirmed = false });
        });
        Assert.Equal("step_up_required", (await unconfirmed.SendAsync(new CreateApiKeyCommand("Ключ", Reading, 1))).Error?.Code);
    }

    [Fact]
    public async Task One_revokes_only_ones_own_keys_and_an_administrator_those_of_the_organization()
    {
        var owner = User(_cabinet.EmployeeA, Permissions.Integrations.Use, Permissions.Documents.View);
        var created = (await owner.SendAsync(new CreateApiKeyCommand("Ключ", Reading, 30))).Ok();
        var elsewhere = new ApiKey(Guid.NewGuid(), _cabinet.EmployeeB.Id, _cabinet.B.Id, "Чужий", new byte[ApiKey.HashLength], Reading, "stamp", _time.GetUtcNow(), _time.GetUtcNow().AddDays(1));
        _cabinet.Master.Add(elsewhere);
        await _cabinet.Master.SaveChangesAsync(Token);

        var stranger = User(_cabinet.EmployeeS, Permissions.Integrations.Use);
        Assert.Equal(ErrorType.NotFound, (await stranger.SendAsync(new RevokeApiKeyCommand(created.Id))).Failure());

        var hr = User(_cabinet.HrA, Permissions.Users.Manage);
        Assert.Equal([created.Id], (await hr.SendAsync(new ListAllApiKeysQuery())).Select(static k => k.Id));
        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new RevokeMemberApiKeyCommand(elsewhere.Id))).Failure());
        Assert.True((await hr.SendAsync(new RevokeMemberApiKeyCommand(created.Id))).IsSuccess);

        var ended = await _cabinet.Master.Set<ApiKey>().AsNoTracking().SingleAsync(k => k.Id == created.Id, Token);
        Assert.Equal(ApiKeyEnd.RevokedByAdministrator, ended.EndReason);
        Assert.Contains(AuditActions.ApiKeyRevoked, _audit.Actions());
    }

    [Fact]
    public async Task A_restored_master_ends_every_key()
    {
        var me = User(_cabinet.EmployeeA, Permissions.Integrations.Use, Permissions.Documents.View);
        (await me.SendAsync(new CreateApiKeyCommand("Ключ", Reading, 30))).Ok();

        Assert.Equal(1, await new ApiKeyCopies(_cabinet.Master, _time).EndAsync(Token));
        Assert.Equal(0, await new ApiKeyCopies(_cabinet.Master, _time).EndAsync(Token));

        Assert.Equal(ApiKeyEnd.Restored, (await _cabinet.Master.Set<ApiKey>().AsNoTracking().SingleAsync(Token)).EndReason);
    }

    [Fact]
    public async Task Keys_made_at_the_same_moment_never_pass_the_limit_together()
    {
        var me = User(_cabinet.EmployeeA, Permissions.Integrations.Use, Permissions.Documents.View);
        for (var i = 1; i < 10; i++)
        {
            (await me.SendAsync(new CreateApiKeyCommand($"Ключ {i}", Reading, 1))).Ok();
        }

        var contexts = new List<DbContext>();
        try
        {
            var sessions = Requests(_cabinet.EmployeeA, [Permissions.Integrations.Use, Permissions.Documents.View], contexts);
            var results = await Task.WhenAll(sessions.Select((session, i) => session.SendAsync(new CreateApiKeyCommand($"Новий {i}", Reading, 1))));

            Assert.All(results.Where(static r => !r.IsSuccess), static r => Assert.Equal(CreateApiKeyHandler.LimitCode, r.Error?.Code));
            Assert.Single(results, static r => r.IsSuccess);
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync();
            }
        }

        Assert.Equal(10, await _cabinet.Master.Set<ApiKey>().CountAsync(Token));
    }

    /// <summary>
    /// The services of a person with exactly these permissions.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services User(User user, params string[] permissions) => _cabinet.As(user, permissions, Configure);

    /// <summary>
    /// Eight sessions of one person, each a request of its own with contexts and an e-mail queue of its own.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="permissions">Their permissions.</param>
    /// <param name="contexts">Takes the contexts, for the caller to close.</param>
    /// <returns>The sessions.</returns>
    private List<TwoOrganizations.Services> Requests(User user, string[] permissions, List<DbContext> contexts)
        => [.. Enumerable.Range(0, 8).Select(_ => _cabinet.As(user, permissions, services => Separate(services, contexts)))];

    /// <summary>
    /// Gives a session contexts and an e-mail queue of its own, as a request of its own has them.
    /// </summary>
    /// <param name="services">The services of the session.</param>
    /// <param name="contexts">Takes the contexts, for the caller to close.</param>
    private void Separate(IServiceCollection services, List<DbContext> contexts)
    {
        Configure(services);
        var master = new MasterDbContext(_database.MasterOptions);
        var db = new OrganizationDbContext(_database.OrganizationOptions);
        contexts.AddRange([master, db]);
        services.RemoveAll<IDomainEventSource>();
        services.AddSingleton(master);
        services.AddSingleton(db);
        services.AddSingleton<IDomainEventSource>(master);
        services.AddSingleton<IDomainEventSource>(db);
        services.AddSingleton<IEmailOutbox>(new TwoOrganizations.RecordedEmails());
    }

    /// <summary>
    /// The clock, the audit trail and empty settings.
    /// </summary>
    /// <param name="services">The services.</param>
    private void Configure(IServiceCollection services)
    {
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<TimeProvider>(_time);
        _audit.Register(services);
    }
}
