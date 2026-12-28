using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Integrations.Scim.Connections.Commands.CreateScimConnection;
using ODC.Modules.Integrations.Scim.Connections.Commands.RenewScimToken;
using ODC.Modules.Integrations.Scim.Connections.Commands.RevokeScimConnection;
using ODC.Modules.Integrations.Scim.Connections.Domain;
using ODC.Modules.Integrations.Scim.Connections.Queries.GetScimOptions;
using ODC.Modules.Integrations.Scim.Connections.Queries.ListScimConnections;
using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.UnitTests.Scim;

/// <summary>
/// The rules of making, renewing and ending the provisioning connections, through the real pipeline.
/// </summary>
public sealed class ScimConnectionSliceTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// What an administrator of people holds.
    /// </summary>
    private static readonly string[] Managing = [Permissions.Users.View, Permissions.Users.Manage, Permissions.Documents.View, Permissions.Chats.Use];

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
    /// Initializes a new instance of the <see cref="ScimConnectionSliceTests"/> class.
    /// </summary>
    /// <param name="database">The databases.</param>
    public ScimConnectionSliceTests(PostgresDatabase database)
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
    public async Task A_token_is_shown_once_kept_as_a_hash_audited_and_told_of_without_its_secret()
    {
        var created = (await Hr().SendAsync(Create("Каталог"))).Ok();

        var connection = await _cabinet.Master.Set<ScimConnection>().AsNoTracking().SingleAsync(Token);
        Assert.Equal((created.Id, _cabinet.A.Id, _cabinet.HrA.Id), (connection.Id, connection.OrganizationId, connection.CreatedById));
        Assert.Equal(ScimToken.Read(created.Token)!.Value.SecretHash, connection.TokenHash);
        Assert.Equal(_time.GetUtcNow().AddDays(30), connection.ExpiresAt);
        Assert.Equal("https://odc.test/o/A/api/v1/scim/v2", created.BaseUrl);
        Assert.Equal([AuditActions.ScimConnectionCreated], _audit.Actions());
        var secret = created.Token[^43..];
        Assert.DoesNotContain(secret, _audit.Entries[0].Details, StringComparison.Ordinal);
        var email = Assert.Single(_cabinet.Emails.Sent);
        Assert.DoesNotContain(secret, email.Html + email.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Making_and_renewing_a_token_need_a_fresh_confirmation()
    {
        var connection = (await Hr().SendAsync(Create("Каталог"))).Ok();
        var tired = Hr(confirmed: false);

        Assert.Equal("step_up_required", (await tired.SendAsync(Create("Ще один"))).Error?.Code);
        Assert.Equal("step_up_required", (await tired.SendAsync(new RenewScimTokenCommand(connection.Id, 30))).Error?.Code);
    }

    [Fact]
    public async Task A_connection_gives_only_a_role_without_power_over_people_in_a_unit_its_maker_administers()
    {
        var hr = Hr();

        Assert.False((await hr.SendAsync(new CreateScimConnectionCommand("Кадри", _cabinet.AHr.Id, _cabinet.Hr.Id, 30))).IsSuccess);
        Assert.False((await hr.SendAsync(new CreateScimConnectionCommand("Адміністратор", _cabinet.AHr.Id, _cabinet.Administrator.Id, 30))).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new CreateScimConnectionCommand("Чужий", _cabinet.BProj.Id, _cabinet.Employee.Id, 30))).Failure());

        var options = await hr.SendAsync(new GetScimOptionsQuery());
        Assert.Contains(options.Roles, r => r.Id == _cabinet.Employee.Id);
        Assert.DoesNotContain(options.Roles, r => r.Id == _cabinet.Hr.Id || r.Id == _cabinet.Administrator.Id || r.Id == _cabinet.HelpDesk.Id);
        Assert.DoesNotContain(options.Units, u => u.Id == _cabinet.BProj.Id);
    }

    [Fact]
    public async Task A_platform_administrator_gives_no_role_over_people_either()
    {
        var admin = _cabinet.As(_cabinet.Admin, services => Configure(services, confirmed: true));

        Assert.Equal(ProvisioningCodes.Target, (await admin.SendAsync(new CreateScimConnectionCommand("Кадри", _cabinet.AHr.Id, _cabinet.Hr.Id, 30))).Error?.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task A_token_lives_from_a_day_to_the_longest_life(int days)
        => Assert.Equal(ScimIssuing.LifetimeCode, (await Hr().SendAsync(new CreateScimConnectionCommand("Каталог", _cabinet.AHr.Id, _cabinet.Employee.Id, days))).Error?.Code);

    [Fact]
    public async Task An_organization_has_a_few_connections_and_an_ended_one_makes_room()
    {
        var hr = Hr();
        var first = (await hr.SendAsync(Create("Каталог 0"))).Ok();
        for (var i = 1; i < 5; i++)
        {
            (await hr.SendAsync(Create($"Каталог {i}"))).Ok();
        }

        Assert.Equal(CreateScimConnectionHandler.LimitCode, (await hr.SendAsync(Create("Зайвий"))).Error?.Code);

        Assert.True((await hr.SendAsync(new RevokeScimConnectionCommand(first.Id))).IsSuccess);
        Assert.True((await hr.SendAsync(Create("Новий"))).IsSuccess);
    }

    [Fact]
    public async Task Connections_two_managers_make_at_the_same_moment_never_pass_the_limit_together()
    {
        var hr = Hr();
        for (var i = 1; i < 5; i++)
        {
            (await hr.SendAsync(Create($"Каталог {i}"))).Ok();
        }

        var contexts = new List<DbContext>();
        try
        {
            var sessions = Requests(contexts);
            var results = await Task.WhenAll(sessions.Select((session, i) => session.SendAsync(Create($"Новий {i}"))));

            Assert.All(results.Where(static r => !r.IsSuccess), static r => Assert.Equal(CreateScimConnectionHandler.LimitCode, r.Error?.Code));
            Assert.Single(results, static r => r.IsSuccess);
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync();
            }
        }

        Assert.Equal(5, await _cabinet.Master.Set<ScimConnection>().CountAsync(Token));
    }

    [Fact]
    public async Task A_renewal_replaces_the_token_and_an_ended_connection_is_not_renewed()
    {
        var hr = Hr();
        var created = (await hr.SendAsync(Create("Каталог"))).Ok();

        var renewed = (await hr.SendAsync(new RenewScimTokenCommand(created.Id, 60))).Ok();

        Assert.Equal(created.Id, renewed.Id);
        var kept = await _cabinet.Master.Set<ScimConnection>().AsNoTracking().SingleAsync(Token);
        Assert.Equal(ScimToken.Read(renewed.Token)!.Value.SecretHash, kept.TokenHash);
        Assert.NotEqual(ScimToken.Read(created.Token)!.Value.SecretHash, kept.TokenHash);

        Assert.True((await hr.SendAsync(new RevokeScimConnectionCommand(created.Id))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new RenewScimTokenCommand(created.Id, 60))).Failure());
        Assert.NotNull(Assert.Single(await hr.SendAsync(new ListScimConnectionsQuery())).EndedAt);
        Assert.Equal([AuditActions.ScimConnectionCreated, AuditActions.ScimConnectionRenewed, AuditActions.ScimConnectionRevoked], _audit.Actions());
    }

    [Fact]
    public async Task A_connection_of_another_organization_is_unknown()
    {
        var foreign = new ScimConnection(Guid.NewGuid(), _cabinet.B.Id, "Каталог Б", _cabinet.BProj.Id, _cabinet.Employee.Id, _cabinet.EmployeeB.Id, _time.GetUtcNow());
        foreign.Issue(new byte[ScimConnection.HashLength], _time.GetUtcNow().AddDays(1));
        _cabinet.Master.Add(foreign);
        await _cabinet.Master.SaveChangesAsync(Token);
        var hr = Hr();

        Assert.Empty(await hr.SendAsync(new ListScimConnectionsQuery()));
        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new RenewScimTokenCommand(foreign.Id, 30))).Failure());
        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new RevokeScimConnectionCommand(foreign.Id))).Failure());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("odc_scim_")]
    [InlineData("odc_pat_00000000000000000000000000000000_0000000000000000000000000000000000000000000")]
    [InlineData("odc_scim_0000000000000000000000000000000g_0000000000000000000000000000000000000000000")]
    [InlineData("odc_scim_00000000000000000000000000000000_000000000000000000000000000000000000000000!")]
    public void Another_text_is_no_token(string? text) => Assert.Null(ScimToken.Read(text));

    /// <summary>
    /// A command that makes a connection for the HR division of A.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The command.</returns>
    private CreateScimConnectionCommand Create(string name) => new(name, _cabinet.AHr.Id, _cabinet.Employee.Id, 30);

    /// <summary>
    /// The administrator of the people of A.
    /// </summary>
    /// <param name="confirmed">Whether they confirmed a moment ago that it is they.</param>
    /// <returns>Their services.</returns>
    private TwoOrganizations.Services Hr(bool confirmed = true) => _cabinet.As(_cabinet.HrA, Managing, services => Configure(services, confirmed));

    /// <summary>
    /// Eight requests at once, of the administrator of people and of the platform's in turn, each with contexts and an e-mail
    /// queue of its own: the lock of one person's account would not make them wait for each other.
    /// </summary>
    /// <param name="contexts">Takes the contexts, for the caller to close.</param>
    /// <returns>The services of the requests.</returns>
    private List<TwoOrganizations.Services> Requests(List<DbContext> contexts)
    {
        return [.. Enumerable.Range(0, 8).Select(i => i % 2 == 0 ? _cabinet.As(_cabinet.HrA, Managing, Separate) : _cabinet.As(_cabinet.Admin, Separate))];

        void Separate(IServiceCollection services)
        {
            Configure(services, confirmed: true);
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
    }

    /// <summary>
    /// Adds what the slices need beside the cabinet.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="confirmed">Whether the person confirmed a moment ago that it is they.</param>
    private void Configure(IServiceCollection services, bool confirmed)
    {
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = confirmed });
        _audit.Register(services);
    }
}
