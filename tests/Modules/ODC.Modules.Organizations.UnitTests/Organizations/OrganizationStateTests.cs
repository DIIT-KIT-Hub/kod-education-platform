using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using ODC.Modules.Organizations.Organizations.Commands.DeleteOrganization;
using ODC.Modules.Organizations.Organizations.Commands.ResumeOrganization;
using ODC.Modules.Organizations.Organizations.Commands.RotateOrganizationPasswords;
using ODC.Modules.Organizations.Organizations.Commands.SuspendOrganization;
using ODC.Modules.Organizations.Organizations.Queries.ListOrganizations;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.UnitTests.Organizations;

/// <summary>
/// The states of an organization through its slices and the real provisioning, where no database of an organization is
/// touched: what is refused before anything changes, the suspension that ends only the sessions of its own people, and
/// the registry following a renamed root unit. Creating, resuming and rotating for real are in the integration tests.
/// </summary>
public sealed class OrganizationStateTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B, both in the registry with the master's credentials.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The test databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationStateTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public OrganizationStateTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the master database's connection (the locks are taken on it).
    /// </summary>
    private string MasterConnection => _world.Master.Database.GetConnectionString()!;

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task An_unknown_organization_is_not_found_by_any_change()
    {
        var admin = As(_world.Admin);
        var unknown = Guid.NewGuid();

        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new SuspendOrganizationCommand(unknown))).Failure());
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new ResumeOrganizationCommand(unknown))).Failure());
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new RotateOrganizationPasswordsCommand(unknown))).Failure());
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new DeleteOrganizationCommand(unknown, "X"))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await As(_world.StewardA).SendAsync(new SuspendOrganizationCommand(_world.B.Id))).Failure());
    }

    [Fact]
    public async Task A_suspension_ends_the_sessions_of_those_who_work_nowhere_else_and_the_last_active_one_stays()
    {
        var identity = new ScriptedIdentity(_world.Master);
        _world.WorksElsewhere(_world.EmployeeB, _world.B.Id);
        _world.WorksElsewhere(_world.Shared, _world.B.Id);
        _world.WorksElsewhere(_world.Shared, _world.A.Id);
        var admin = As(_world.Admin, identity);

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new ResumeOrganizationCommand(_world.B.Id))).Failure());
        Assert.True((await admin.SendAsync(new SuspendOrganizationCommand(_world.B.Id))).IsSuccess);

        Assert.Equal(OrganizationState.Suspended, State(_world.B.Id));
        Assert.Equal([$"InvalidateSessions {_world.EmployeeB.Email}"], identity.Calls);
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new SuspendOrganizationCommand(_world.B.Id))).Failure());
        Assert.Equal("Не можна призупинити останню активну організацію.", (await admin.SendAsync(new SuspendOrganizationCommand(_world.A.Id))).Error?.Message);
        Assert.Equal(OrganizationState.Active, State(_world.A.Id));

        // Deleting asks for the code typed again.
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new DeleteOrganizationCommand(_world.B.Id, "A"))).Failure());
        Assert.Equal(OrganizationState.Suspended, State(_world.B.Id));
    }

    [Fact]
    public async Task Passwords_are_rotated_only_for_own_roles_and_once_at_a_time()
    {
        var admin = As(_world.Admin);
        Assert.Equal("База цієї організації не має власних паролів: вона працює з обліковим записом головної бази. Змінювати нічого.", (await admin.SendAsync(new RotateOrganizationPasswordsCommand(_world.B.Id))).Error?.Message);

        var b = _world.Master.Organizations.Single(o => o.Id == _world.B.Id);
        b.BeginCreation("owner", "app", "files");
        b.Activate();
        b.BeginPasswordChange("owner-2", "app-2");
        _world.Master.SaveChanges();

        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new RotateOrganizationPasswordsCommand(_world.B.Id))).Failure());
        var after = _world.Master.Organizations.AsNoTracking().Single(o => o.Id == _world.B.Id);
        Assert.Equal(("owner", "owner-2"), (after.OwnerPassword, after.PendingOwnerPassword));
    }

    [Fact]
    public async Task The_registry_follows_a_renamed_root_unit_and_refuses_a_code_another_organization_has()
    {
        var provisioning = As(_world.Admin).Get<OrganizationProvisioning>();

        Assert.True((await provisioning.RenameAsync(_world.A.Id, " a-new ", "Нова назва", "НН", TestContext.Current.CancellationToken)).IsSuccess);
        Assert.Equal(ErrorType.Conflict, (await provisioning.RenameAsync(_world.A.Id, "b", "Інша", null, TestContext.Current.CancellationToken)).Failure());
        Assert.True((await provisioning.RenameAsync(Guid.NewGuid(), "GHOST", "Нікого", null, TestContext.Current.CancellationToken)).IsSuccess);

        var a = _world.Master.Organizations.AsNoTracking().Single(o => o.Id == _world.A.Id);
        Assert.Equal(("A-NEW", "Нова назва", (string?)"НН"), (a.Code, a.Name, a.ShortName));
        Assert.DoesNotContain(_world.Master.Organizations.AsNoTracking(), o => o.Code == "GHOST");
    }

    [Fact]
    public async Task A_code_that_is_reserved_or_gives_the_database_of_another_organization_is_refused()
    {
        // Reviews TEN-N1 and TEN-N2. The registration looks for a database and roles of the name on the server.
        var token = TestContext.Current.CancellationToken;
        var provisioning = As(_world.Admin, configure: UseTheMaster).Get<OrganizationProvisioning>();
        Task<Result<Guid>> CreateAsync(string code) => provisioning.CreateAsync(code, code, null, _world.OrganizationType.Id, 1, token);
        Task<Result> RenameAsync(string code) => provisioning.RenameAsync(_world.A.Id, code, "Нова назва", null, token);

        foreach (var reserved in new[] { "platform", "Platform", "show", "accept", "--all", "-x", "_x" })
        {
            Assert.Equal(ErrorType.Validation, (await CreateAsync(reserved)).Failure());
            Assert.Equal(ErrorType.Validation, (await RenameAsync(reserved)).Failure());
        }

        // Beside FUND, in both orders, the codes that formerly named its scratch databases are ordinary ones now.
        foreach (var code in new[] { "FUND", "FUND-OLD", "FUND_RST", "BANK_OLD", "BANK-RST", "BANK" })
        {
            Assert.True((await CreateAsync(code)).IsSuccess, code);
        }

        // Two codes of one database name are not, and the refusal says why.
        foreach (var (code, taken) in new[] { ("FUND_OLD", "FUND-OLD"), ("FUND-RST", "FUND_RST") })
        {
            var refused = await CreateAsync(code);
            Assert.Equal(ErrorType.Conflict, refused.Failure());
            Assert.Contains($"яку вже займає організація «{taken}»", refused.Error?.Message, StringComparison.Ordinal);
            Assert.Equal(ErrorType.Conflict, (await RenameAsync(code)).Failure());
        }

        Assert.Equal("A", _world.Master.Organizations.AsNoTracking().Single(o => o.Id == _world.A.Id).Code);
        Assert.Equal(8, await _world.Master.Organizations.CountAsync(token));

        // One registered under a reserved word before keeps it while its names change.
        await _world.Master.Organizations.Where(o => o.Id == _world.B.Id).ExecuteUpdateAsync(static set => set.SetProperty(static o => o.Code, "PLATFORM"), token);
        _world.Master.ChangeTracker.Clear();
        Assert.True((await provisioning.RenameAsync(_world.B.Id, "platform", "Інша назва", null, token)).IsSuccess);
        Assert.Equal("Інша назва", _world.Master.Organizations.AsNoTracking().Single(o => o.Id == _world.B.Id).Name);
    }

    [Fact]
    public async Task Restoring_and_deleting_one_organization_leaves_the_databases_of_the_others()
    {
        // Review TEN-N1: the databases of FUND-OLD and FUND-RST were the scratch databases of FUND.
        var token = TestContext.Current.CancellationToken;
        var name = $"{new NpgsqlConnectionStringBuilder(MasterConnection).Database}_org_fund_{Guid.NewGuid().ToString("N")[..8]}";
        string InsideOf(string database) => new NpgsqlConnectionStringBuilder(MasterConnection) { Database = database, Pooling = false, CommandTimeout = 300 }.ConnectionString;
        async Task<object?> RunAsync(string database, string sql)
        {
            await using var connection = new NpgsqlConnection(InsideOf(database));
            await connection.OpenAsync(token);
            await using var command = new NpgsqlCommand(sql, connection);
            return await command.ExecuteScalarAsync(token);
        }

        var fund = new Organization(Guid.NewGuid(), "FUND", "Фонд", name);
        Organization[] others = [new(Guid.NewGuid(), "FUND-OLD", "Старий фонд", name + "_old"), new(Guid.NewGuid(), "FUND_RST", "Інший фонд", name + "_rst")];
        _world.Master.Organizations.AddRange([fund, .. others]);
        await _world.Master.SaveChangesAsync(token);
        var admin = As(_world.Admin, configure: UseTheMaster).Get<OrganizationDatabaseAdmin>();
        await using var server = new NpgsqlConnection(InsideOf("postgres"));
        await server.OpenAsync(token);
        try
        {
            foreach (var organization in others.Prepend(fund))
            {
                await admin.CreateAsync(organization, token);
                await RunAsync(organization.DatabaseName, "CREATE TABLE work AS SELECT 'before' AS state");
            }

            async Task AssertOthersKeptAsync()
            {
                foreach (var other in others)
                {
                    Assert.Equal("before", await RunAsync(other.DatabaseName, "SELECT state FROM work"));
                }
            }

            // A restore, whole.
            var scratch = await admin.CreateRestoreDatabaseAsync(fund, token);
            await RunAsync(scratch, "CREATE TABLE work AS SELECT 'restored' AS state");
            await admin.ReplaceDatabaseAsync(fund, scratch, token);
            Assert.Equal("restored", await RunAsync(fund.DatabaseName, "SELECT state FROM work"));
            await AssertOthersKeptAsync();

            // The second line: a registry that gives the very scratch name to another organization stops everything.
            var taken = new Organization(Guid.NewGuid(), "TAKEN", "Чужа база", name + OrganizationDatabaseAdmin.PreviousSuffix);
            _world.Master.Organizations.Add(taken);
            await _world.Master.SaveChangesAsync(token);
            scratch = await admin.CreateRestoreDatabaseAsync(fund, token);
            Func<Task>[] refusals = [() => admin.ReplaceDatabaseAsync(fund, scratch, token), () => admin.DropReplacedDatabaseAsync(fund, token), () => admin.DropAsync(fund, token)];
            foreach (var refusal in refusals)
            {
                Assert.Contains("(TAKEN)", (await Assert.ThrowsAsync<InvalidOperationException>(refusal)).Message, StringComparison.Ordinal);
            }

            Assert.Equal("restored", await RunAsync(fund.DatabaseName, "SELECT state FROM work"));
            _world.Master.Organizations.Remove(taken);
            await _world.Master.SaveChangesAsync(token);

            // The deletion, with the scratch database left by the restore that was refused.
            await admin.DropAsync(fund, token);
            Assert.False(await admin.DatabaseExistsAsync(fund, token));
            Assert.False(await admin.RestoreDatabaseExistsAsync(fund, token));
            await AssertOthersKeptAsync();
        }
        finally
        {
            foreach (var database in new[] { name, name + OrganizationDatabaseAdmin.RestoreSuffix, name + OrganizationDatabaseAdmin.PreviousSuffix, name + "_old", name + "_rst" })
            {
                await TestDatabases.DropAsync(server, database, CancellationToken.None);
            }
        }
    }

    [Fact]
    public async Task A_failed_creation_removes_an_organization_only_while_the_database_says_it_is_being_created()
    {
        // Review R5-Q06: the cleanup reads the organization again; one that became active (a save whose answer was lost),
        // suspended or is being deleted is never removed, whatever the failed step still holds in memory.
        var services = As(_world.Admin);
        var provisioning = services.Get<OrganizationProvisioning>();
        var master = services.Get<ODC.Platform.Infrastructure.Persistence.Contexts.MasterDbContext>();
        var token = TestContext.Current.CancellationToken;

        // What the failed step holds says "being created"; the database says active.
        var held = await master.Organizations.SingleAsync(o => o.Id == _world.B.Id, token);
        held.BeginCreation("owner", "app", "files");
        Assert.False(await provisioning.RemoveFailedCreationAsync(_world.B.Id));
        Assert.Equal(OrganizationState.Active, State(_world.B.Id));

        var b = _world.Master.Organizations.Single(o => o.Id == _world.B.Id);
        b.Suspend();
        _world.Master.SaveChanges();
        Assert.False(await provisioning.RemoveFailedCreationAsync(_world.B.Id));
        Assert.Equal(OrganizationState.Suspended, State(_world.B.Id));

        // The cleanup cleared the change tracker of the context it shares with the world: read the organization again.
        b = _world.Master.Organizations.Single(o => o.Id == _world.B.Id);
        b.BeginDeletion("ticket", DateTimeOffset.UtcNow);
        _world.Master.SaveChanges();
        Assert.False(await provisioning.RemoveFailedCreationAsync(_world.B.Id));
        Assert.Equal(OrganizationState.Deleting, State(_world.B.Id));

        Assert.False(await provisioning.RemoveFailedCreationAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task A_deletion_that_keeps_failing_is_tried_again_after_growing_pauses_not_at_every_round()
    {
        // Review R4-V04: every attempt exports the whole trail; here every attempt fails (no database server answers).
        var b = _world.Master.Organizations.Single(o => o.Id == _world.B.Id);
        b.Suspend();
        var services = As(_world.Admin);
        Decide(services, b);
        _world.Master.SaveChanges();

        // After the decision, which is due from its own moment on.
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var background = new OrganizationCreationService(services.Get<IServiceScopeFactory>(), new OrganizationCreationQueue(), time, NullLogger<OrganizationCreationService>.Instance);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(0, await background.FinishDeletionsAsync(token));
        Assert.Equal((1, time.GetUtcNow() + OrganizationCreationService.Period), background.DeletionPauseOf(b.Id));

        // Review R5-V05: why it failed and when, for the organization's card — never the connection's password.
        var failed = _world.Master.Organizations.AsNoTracking().Single(o => o.Id == b.Id);
        Assert.Matches("^[A-Za-z]+Exception: .+", failed.DeletionError);
        Assert.DoesNotContain("Password=none", failed.DeletionError, StringComparison.Ordinal);
        Assert.InRange(DateTimeOffset.UtcNow - failed.DeletionFailedAt!.Value, TimeSpan.Zero, TimeSpan.FromMinutes(5));

        // The register tells when it failed, so nobody has to open every card to find the one that is stuck.
        var register = (await As(_world.Admin).SendAsync(new ListOrganizationsQuery())).Ok();
        Assert.Equal(failed.DeletionFailedAt, Assert.Single(register, o => o.Id == b.Id).DeletionFailedAt);
        Assert.Null(Assert.Single(register, o => o.Id == _world.A.Id).DeletionFailedAt);

        // Within the pause nothing is tried: the count stays.
        time.Advance(OrganizationCreationService.Period - TimeSpan.FromSeconds(1));
        await background.FinishDeletionsAsync(token);
        Assert.Equal(1, background.DeletionPauseOf(b.Id)?.Failures);

        time.Advance(TimeSpan.FromSeconds(1));
        await background.FinishDeletionsAsync(token);
        Assert.Equal((2, time.GetUtcNow() + (OrganizationCreationService.Period * 2)), background.DeletionPauseOf(b.Id));
        Assert.Equal(OrganizationState.Deleting, State(b.Id));
    }

    [Fact]
    public async Task A_deletion_does_not_wait_for_an_archive_of_its_trail_under_way()
    {
        // Review R4-W05: the background work waited without a bound while the operator archived the trail, and with it
        // every creation and every other deletion. It leaves the organization for its next round: no failure, no pause.
        var b = _world.Master.Organizations.Single(o => o.Id == _world.B.Id);
        b.Suspend();
        _world.Master.SaveChanges();
        var services = As(_world.Admin, configure: UseTheMaster);
        var background = new OrganizationCreationService(services.Get<IServiceScopeFactory>(), new OrganizationCreationQueue(), TimeProvider.System, NullLogger<OrganizationCreationService>.Instance);
        var provisioning = services.Get<OrganizationProvisioning>();
        provisioning.RequestWait = TimeSpan.FromMilliseconds(200);
        var token = TestContext.Current.CancellationToken;

        await using var archiving = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.ArchivesOf(b.Id), wait: true, token);
        Assert.NotNull(archiving);

        // The administrator's request decides the deletion and leaves the rest to the background work.
        Assert.True((await provisioning.DeleteAsync(b.Id, atOnce: true, token)).IsSuccess);
        Assert.Equal(OrganizationState.Deleting, State(b.Id));

        Assert.Equal(0, await background.FinishDeletionsAsync(token).WaitAsync(TimeSpan.FromSeconds(30), token));
        Assert.Null(background.DeletionPauseOf(b.Id));
        var left = _world.Master.Organizations.AsNoTracking().Single(o => o.Id == b.Id);
        Assert.Equal((OrganizationState.Deleting, (string?)null), (left.State, left.DeletionError));
    }

    [Fact]
    public async Task A_deletion_tried_again_records_an_empty_trail_once()
    {
        // Review R5-V05: an empty trail leaves no archive to recognize, so every attempt of a deletion that kept failing
        // wrote its entry again. Here every attempt fails right before the database is dropped: its lock was lost.
        var token = TestContext.Current.CancellationToken;
        using var folder = new TemporaryFolder();
        var name = $"{new NpgsqlConnectionStringBuilder(MasterConnection).Database}_org_trail_{Guid.NewGuid().ToString("N")[..8]}";
        var connectionString = new NpgsqlConnectionStringBuilder(MasterConnection) { Database = name, Pooling = false, CommandTimeout = 300 }.ConnectionString;
        await using var server = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" }.ConnectionString);
        await server.OpenAsync(token);
        try
        {
            await using (var created = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options))
            {
                await created.Database.EnsureCreatedAsync(token);
            }

            var services = As(_world.Admin, configure: added =>
            {
                UseTheMaster(added);
                added.AddSingleton<IHostEnvironment>(folder.Environment);
                added.AddSingleton<IAuditLogger>(new MasterAudit(_world.Master));
            });
            var organization = new Organization(Guid.NewGuid(), "TRAIL", "Порожній журнал", name);
            organization.BeginCreation(null, null, services.Get<OrganizationSecrets>().ProtectFileKey(OrganizationSecrets.OwnerOf(organization.Id), EncryptedFile.NewKey()));
            organization.Activate();
            organization.Suspend();
            Decide(services, organization);
            _world.Master.Organizations.Add(organization);
            _world.Master.SaveChanges();

            var provisioning = services.Get<OrganizationProvisioning>();
            await using var held = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.LifecycleOf(organization.Id), wait: true, token);
            await using (var end = new NpgsqlCommand($"SELECT pg_terminate_backend({held!.ProcessId})", server))
            {
                await end.ExecuteNonQueryAsync(token);
            }

            for (var attempt = 0; attempt < 3; attempt++)
            {
                var lost = await Assert.ThrowsAsync<InvalidOperationException>(() => provisioning.RemoveAsync(organization, held, TimeSpan.Zero, token));
                Assert.Contains("was lost", lost.Message, StringComparison.Ordinal);
            }

            var entity = organization.Id.ToString();
            var entry = Assert.Single(await _world.Master.AuditEntries.AsNoTracking().Where(e => e.EntityId == entity).ToListAsync(token));
            Assert.Equal(("organizations.trail-exported", "Журнал аудиту організації TRAIL порожній: зберігати нічого"), (entry.Action, entry.Details));
        }
        finally
        {
            await TestDatabases.DropAsync(server, name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_deletion_waits_for_its_day_and_is_cancelled_until_then()
    {
        var token = TestContext.Current.CancellationToken;
        var b = _world.Master.Organizations.Single(o => o.Id == _world.B.Id);
        b.Suspend();
        _world.Master.SaveChanges();
        var admin = As(_world.Admin);
        var background = new OrganizationCreationService(admin.Get<IServiceScopeFactory>(), new OrganizationCreationQueue(), TimeProvider.System, NullLogger<OrganizationCreationService>.Instance);

        Assert.True((await admin.SendAsync(new DeleteOrganizationCommand(b.Id, b.Code))).IsSuccess);
        var decided = _world.Master.Organizations.AsNoTracking().Single(o => o.Id == b.Id);
        Assert.Equal(OrganizationState.Deleting, decided.State);
        Assert.InRange(decided.DeleteAfter!.Value - DateTimeOffset.UtcNow, TimeSpan.FromDays(6.9), TimeSpan.FromDays(7));
        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new DeleteOrganizationCommand(b.Id, b.Code))).Failure());

        // The background work leaves it alone: no attempt, no failure (every attempt fails here: no server answers).
        Assert.Equal(0, await background.FinishDeletionsAsync(token));
        Assert.Null(background.DeletionPauseOf(b.Id));

        // Nor does a changed date alone hurry it: the sealed decision says when.
        await _world.Master.Organizations.Where(o => o.Id == b.Id).ExecuteUpdateAsync(static set => set.SetProperty(static o => o.DeleteAfter, DateTimeOffset.UnixEpoch), token);
        await background.FinishDeletionsAsync(token);
        Assert.Contains("is due only at", _world.Master.Organizations.AsNoTracking().Single(o => o.Id == b.Id).DeletionError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_the_sealed_decision_of_an_administrator_removes_an_organization()
    {
        // Audit DB-01: a statement run as the master's application role could set the state, and the background work then
        // dropped the database, the files and the key within half a minute.
        var token = TestContext.Current.CancellationToken;
        var name = $"{new NpgsqlConnectionStringBuilder(MasterConnection).Database}_org_kept_{Guid.NewGuid().ToString("N")[..8]}";
        var connectionString = new NpgsqlConnectionStringBuilder(MasterConnection) { Database = name, Pooling = false, CommandTimeout = 300 }.ConnectionString;
        await using var server = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" }.ConnectionString);
        await server.OpenAsync(token);
        try
        {
            await using (var created = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options))
            {
                await created.Database.EnsureCreatedAsync(token);
                created.AuditEntries.Add(new AuditEntry(DateTimeOffset.UtcNow, "users.created", null, null, null, null, "Чиясь робота", null));
                await created.SaveChangesAsync(token);
            }

            var services = As(_world.Admin, configure: UseTheMaster);
            var provisioning = services.Get<OrganizationProvisioning>();
            var secrets = services.Get<OrganizationSecrets>();
            var organization = new Organization(Guid.NewGuid(), "KEPT", "Лишається", name);
            organization.BeginCreation(null, null, secrets.ProtectFileKey(OrganizationSecrets.OwnerOf(organization.Id), EncryptedFile.NewKey()));
            organization.Activate();
            _world.Master.Organizations.Add(organization);
            _world.Master.SaveChanges();
            var id = organization.Id;
            async Task SetAsync(OrganizationState state, string? ticket)
            {
                await _world.Master.Organizations.Where(o => o.Id == id).ExecuteUpdateAsync(set => set.SetProperty(static o => o.State, state).SetProperty(static o => o.DeletionTicket, ticket), token);
                _world.Master.ChangeTracker.Clear();
            }

            // "Being deleted" without a decision, with another organization's, with one for another database.
            var now = DateTimeOffset.UtcNow;
            string?[] forged = [null, "forged", secrets.SealDeletion(new Organization(_world.B.Id, "OTHER", "Інша", name), now, now), secrets.SealDeletion(new Organization(id, "KEPT", "Лишається", name + "x"), now, now)];
            foreach (var ticket in forged)
            {
                await SetAsync(OrganizationState.Deleting, ticket);
                var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => provisioning.FinishDeletionAsync(id, wait: false, token));
                Assert.Contains("no valid decision", refused.Message, StringComparison.Ordinal);
            }

            // "Being created" of one people worked in: no failed creation.
            await SetAsync(OrganizationState.Creating, null);
            var worked = await Assert.ThrowsAsync<InvalidOperationException>(() => provisioning.RemoveFailedCreationAsync(id));
            Assert.Contains("people already worked", worked.Message, StringComparison.Ordinal);

            await using (var exists = new NpgsqlCommand("SELECT count(*) FROM pg_database WHERE datname = @name", server))
            {
                exists.Parameters.AddWithValue("name", name);
                Assert.Equal(1L, await exists.ExecuteScalarAsync(token));
            }

            // An administrator takes the forged deletion back.
            await SetAsync(OrganizationState.Deleting, "forged");
            Assert.True((await provisioning.CancelDeletionAsync(id, token)).IsSuccess);
            Assert.Equal(OrganizationState.Suspended, State(id));
        }
        finally
        {
            await TestDatabases.DropAsync(server, name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Every_change_of_an_organizations_life_answers_busy_while_another_operation_holds_its_lock()
    {
        // Review R5-08: a backup, a restore or a rotation of the operator (here the test) holds the lifecycle lock of B;
        // the administration's requests wait a little, answer 409 organization_busy and change nothing.
        var identity = new ScriptedIdentity(_world.Master);
        var services = As(_world.Admin, identity);
        var provisioning = services.Get<OrganizationProvisioning>();
        provisioning.RequestWait = TimeSpan.FromMilliseconds(200);
        var token = TestContext.Current.CancellationToken;

        await using (var held = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.LifecycleOf(_world.B.Id), wait: true, token))
        {
            Assert.NotNull(held);
            Assert.Equal("organization_busy", (await provisioning.SuspendAsync(_world.B.Id, token)).Error?.Code);
            Assert.Equal("organization_busy", (await provisioning.ResumeAsync(_world.B.Id, token)).Error?.Code);
            Assert.Equal("organization_busy", (await provisioning.RotatePasswordsAsync(_world.B.Id, token)).Error?.Code);
            Assert.Equal("organization_busy", (await provisioning.DeleteAsync(_world.B.Id, atOnce: true, token)).Error?.Code);
            Assert.Equal(ErrorType.Conflict, (await provisioning.SuspendAsync(_world.B.Id, token)).Failure());
            Assert.Equal(OrganizationState.Active, State(_world.B.Id));
            Assert.Empty(identity.Calls);

            // The lock is the organization's: another one is suspended meanwhile.
            Assert.True((await provisioning.SuspendAsync(_world.A.Id, token)).IsSuccess);
            Assert.Equal(OrganizationState.Suspended, State(_world.A.Id));
        }

        // Released: B is the last active organization now, so its suspension is refused for that, not as busy.
        Assert.Equal("Не можна призупинити останню активну організацію.", (await provisioning.SuspendAsync(_world.B.Id, token)).Error?.Message);
    }

    [Fact]
    public async Task Suspensions_take_turns_so_two_at_once_never_suspend_the_last_active_organization()
    {
        // Review R5-08: the rule "never the last active one" counts under the lock of the platform's administrators;
        // while another suspension holds it, this one waits, then answers busy.
        var services = As(_world.Admin, new ScriptedIdentity(_world.Master));
        var provisioning = services.Get<OrganizationProvisioning>();
        provisioning.RequestWait = TimeSpan.FromMilliseconds(200);
        var token = TestContext.Current.CancellationToken;

        await using (var held = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.PlatformAdministrators, wait: true, token))
        {
            Assert.NotNull(held);
            Assert.Equal("organization_busy", (await provisioning.SuspendAsync(_world.B.Id, token)).Error?.Code);
            Assert.Equal(OrganizationState.Active, State(_world.B.Id));
        }

        // A suspension that waits long enough goes on once the holder is done.
        provisioning.RequestWait = TimeSpan.FromSeconds(30);
        await using (var held = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.PlatformAdministrators, wait: true, token))
        {
            var suspension = provisioning.SuspendAsync(_world.B.Id, token);
            await Task.Delay(TimeSpan.FromMilliseconds(200), token);
            Assert.False(suspension.IsCompleted);
            await held!.DisposeAsync();
            Assert.True((await suspension).IsSuccess);
        }

        Assert.Equal(OrganizationState.Suspended, State(_world.B.Id));
        Assert.Equal("Не можна призупинити останню активну організацію.", (await provisioning.SuspendAsync(_world.A.Id, token)).Error?.Message);
    }

    [Fact]
    public async Task An_organization_without_which_nobody_administers_the_platform_is_not_suspended()
    {
        // Audit finding TEN-04: B stayed active, so A was suspended with every administrator in it, and nobody could resume it.
        var token = TestContext.Current.CancellationToken;
        _world.Admin.PasswordHash = "hash";
        await _world.Master.SaveChangesAsync(token);
        var people = new Dictionary<Guid, OrganizationDbContext?> { [_world.A.Id] = _world.Db };
        var identity = new ScriptedIdentity(_world.Master);
        var admin = As(_world.Admin, identity, services => services.AddSingleton<IAcrossOrganizations>(provider => new SingleOrganization(provider) { DatabaseOf = o => people.GetValueOrDefault(o.Id) }));

        // B does not answer: somebody there may administer the platform, or nobody.
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => admin.SendAsync(new SuspendOrganizationCommand(_world.A.Id)));
        Assert.Equal(OrganizationState.Active, State(_world.A.Id));

        // B answers, and nobody works there (the shared database as a transaction that is never committed sees it).
        await using var nobody = new OrganizationDbContext(_database.OrganizationOptions);
        await using var uncommitted = await nobody.Database.BeginTransactionAsync(token);
        await nobody.StaffPositions.ExecuteDeleteAsync(token);
        people[_world.B.Id] = nobody;
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, (await admin.SendAsync(new SuspendOrganizationCommand(_world.A.Id))).Error?.Code);
        Assert.Equal(OrganizationState.Active, State(_world.A.Id));
        Assert.Empty(identity.Calls);

        // The one without administrators is suspended.
        Assert.True((await admin.SendAsync(new SuspendOrganizationCommand(_world.B.Id))).IsSuccess);
        Assert.Equal(OrganizationState.Active, State(_world.A.Id));
    }

    [Fact]
    public async Task The_operators_backup_and_restore_wait_for_the_lock_and_read_the_organization_again_under_it()
    {
        // Review R5-08: the command waits as long as another operation holds the lock, then decides on the state it reads
        // then — an organization being deleted meanwhile is not backed up, an active one is never restored into.
        var provisioning = As(_world.Admin).Get<OrganizationProvisioning>();
        var token = TestContext.Current.CancellationToken;

        Task<string> backup;
        await using (var held = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.LifecycleOf(_world.B.Id), wait: true, token))
        {
            backup = provisioning.BackupAsync(_world.B.Id, scheduled: false, token);
            await Task.Delay(TimeSpan.FromMilliseconds(300), token);
            Assert.False(backup.IsCompleted);

            // What the holder did: the organization is being deleted.
            var b = _world.Master.Organizations.Single(o => o.Id == _world.B.Id);
            b.Suspend();
            b.BeginDeletion("ticket", DateTimeOffset.UtcNow);
            _world.Master.SaveChanges();
        }

        Assert.Contains("Deleting", (await Assert.ThrowsAsync<InvalidOperationException>(() => backup)).Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => provisioning.BackupAsync(Guid.NewGuid(), scheduled: false, token));

        // A restore reads the state under the lock too: A is active, so nothing is read from the folder.
        await Assert.ThrowsAsync<ODC.SharedKernel.Domain.DomainException>(() => provisioning.RestoreAsync(_world.A.Id, Path.Combine(Path.GetTempPath(), "odc-no-backup"), withoutTrail: false, token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => provisioning.RestoreAsync(Guid.NewGuid(), Path.GetTempPath(), withoutTrail: false, token));
    }

    [Fact]
    public void The_pause_of_a_failing_deletion_doubles_up_to_an_hour()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), OrganizationCreationService.PauseAfter(1));
        Assert.Equal(TimeSpan.FromSeconds(60), OrganizationCreationService.PauseAfter(2));
        Assert.Equal(TimeSpan.FromMinutes(16), OrganizationCreationService.PauseAfter(6));
        Assert.Equal(TimeSpan.FromHours(1), OrganizationCreationService.PauseAfter(8));
        Assert.Equal(OrganizationCreationService.LongestPause, OrganizationCreationService.PauseAfter(int.MaxValue));
    }

    /// <summary>
    /// Registers the real provisioning with what it needs here: secrets, a database address nothing opens, storage.
    /// </summary>
    /// <param name="services">The services of a user.</param>
    private static void AddProvisioning(IServiceCollection services)
    {
        services.AddSingleton(new OrganizationSecrets(new EphemeralDataProtectionProvider()));
        services.AddSingleton(static provider => new OrganizationDatabases(
            "Host=organizations.invalid;Database=odc;Username=odc;Password=none",
            provider.GetRequiredService<OrganizationSecrets>(),
            Options.Create(new OrganizationOptions { SeparateRoles = false })));
        services.AddSingleton(new MasterDatabase("Host=organizations.invalid;Database=odc;Username=odc;Password=none", new DatabaseOptions { SeparateRole = false }));
        services.AddSingleton<OrganizationDatabaseAdmin>();
        services.AddSingleton<FileKeys>();
        services.AddSingleton(Options.Create(new StorageOptions()));
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Development });
        services.AddScoped<OrganizationProvisioning>();
        services.AddSingleton<OrganizationCreationQueue>();
        services.AddSingleton<AuditArchives>();
        services.AddSingleton(new AuditAnchors(Path.Combine(Path.GetTempPath(), $"odc-tests-chain-{Guid.NewGuid():N}")));
        services.AddSingleton<AuditChainKeys>();
        services.AddSingleton<PostgresTools>();
        services.AddSingleton<RestoredTrails>();
        services.AddSingleton<OrganizationBackups>();
    }

    /// <summary>
    /// Decides the deletion of a suspended organization as the provisioning does: sealed with its secrets.
    /// </summary>
    /// <param name="services">The services with the secrets.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="grace">How long it waits (nothing: due at once).</param>
    private static void Decide(TwoOrganizations.Services services, Organization organization, TimeSpan grace = default)
    {
        var now = DateTimeOffset.UtcNow;
        organization.BeginDeletion(services.Get<OrganizationSecrets>().SealDeletion(organization, now, now + grace), now + grace);
    }

    /// <summary>
    /// Builds the services of a user with the real provisioning.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="identity">A scripted identity service, if the test reads its calls.</param>
    /// <param name="configure">Replaces services after the provisioning's.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(ODC.Platform.Shared.Domain.Users.User user, ScriptedIdentity? identity = null, Action<IServiceCollection>? configure = null)
        => _world.As(user, services =>
        {
            identity?.Register(services);
            AddProvisioning(services);
            configure?.Invoke(services);
        });

    /// <summary>
    /// Gives the provisioning the server of the tests instead of the address nothing opens: the locks of the trails'
    /// archives and the databases of organizations are there.
    /// </summary>
    /// <param name="services">The services.</param>
    private void UseTheMaster(IServiceCollection services)
    {
        var connection = MasterConnection;
        services.AddSingleton(new MasterDatabase(connection, new DatabaseOptions { SeparateRole = false }));
        services.AddSingleton(provider => new OrganizationDatabases(connection, provider.GetRequiredService<OrganizationSecrets>(), Options.Create(new OrganizationOptions { SeparateRoles = false })));
    }

    /// <summary>
    /// Reads the state of an organization from the registry.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <returns>The state.</returns>
    private OrganizationState State(Guid id) => _world.Master.Organizations.AsNoTracking().Single(o => o.Id == id).State;

    /// <summary>
    /// Writes the entries of the platform's trail with the next save of the master, as the cabinet's logger does.
    /// </summary>
    /// <param name="master">The master database.</param>
    private sealed class MasterAudit(MasterDbContext master) : IAuditLogger
    {
        /// <inheritdoc />
        public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
            => master.AuditEntries.Add(new AuditEntry(DateTimeOffset.UtcNow, action, null, null, entityType, entityId, details, null));

        /// <inheritdoc />
        public void AddFor(string action, Guid userId, string? userName, string? details = null) => Add(action, entityId: userId.ToString(), details: details);

        /// <inheritdoc />
        public void Discard()
        {
            foreach (var entry in master.ChangeTracker.Entries<AuditEntry>().Where(static e => e.State == EntityState.Added).ToList())
            {
                entry.State = EntityState.Detached;
            }
        }

        /// <inheritdoc />
        public Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken)
        {
            Add(action, entityId: userId?.ToString(), details: details);
            return master.SaveChangesAsync(cancellationToken);
        }
    }
}
