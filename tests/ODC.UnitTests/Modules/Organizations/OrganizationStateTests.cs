using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Organizations.Organizations.Commands.DeleteOrganization;
using ODC.Modules.Organizations.Organizations.Commands.ResumeOrganization;
using ODC.Modules.Organizations.Organizations.Commands.RotateOrganizationPasswords;
using ODC.Modules.Organizations.Organizations.Commands.SuspendOrganization;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Organizations;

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
    /// Initializes a new instance of the <see cref="OrganizationStateTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public OrganizationStateTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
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
        Assert.Equal("База цієї організації працює з обліковим записом майстер-бази.", (await admin.SendAsync(new RotateOrganizationPasswordsCommand(_world.B.Id))).Error?.Message);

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
        b.BeginDeletion();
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
        b.BeginDeletion();
        _world.Master.SaveChanges();
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var services = As(_world.Admin);
        var background = new OrganizationCreationService(services.Get<IServiceScopeFactory>(), new OrganizationCreationQueue(), time, NullLogger<OrganizationCreationService>.Instance);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(0, await background.FinishDeletionsAsync(token));
        Assert.Equal((1, time.GetUtcNow() + OrganizationCreationService.Period), background.DeletionPauseOf(b.Id));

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
            Assert.Equal("organization_busy", (await provisioning.DeleteAsync(_world.B.Id, token)).Error?.Code);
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
        // Review R5-08: the rule "never the last active one" counts under the lock of the suspensions; while another
        // suspension holds it, this one waits, then answers busy.
        var services = As(_world.Admin, new ScriptedIdentity(_world.Master));
        var provisioning = services.Get<OrganizationProvisioning>();
        provisioning.RequestWait = TimeSpan.FromMilliseconds(200);
        var token = TestContext.Current.CancellationToken;

        await using (var held = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.Suspensions, wait: true, token))
        {
            Assert.NotNull(held);
            Assert.Equal("organization_busy", (await provisioning.SuspendAsync(_world.B.Id, token)).Error?.Code);
            Assert.Equal(OrganizationState.Active, State(_world.B.Id));
        }

        // A suspension that waits long enough goes on once the holder is done.
        provisioning.RequestWait = TimeSpan.FromSeconds(30);
        await using (var held = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.Suspensions, wait: true, token))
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
    public async Task The_operators_backup_and_restore_wait_for_the_lock_and_read_the_organization_again_under_it()
    {
        // Review R5-08: the command waits as long as another operation holds the lock, then decides on the state it reads
        // then — an organization being deleted meanwhile is not backed up, an active one is never restored into.
        var provisioning = As(_world.Admin).Get<OrganizationProvisioning>();
        var token = TestContext.Current.CancellationToken;

        Task<string> backup;
        await using (var held = await MasterLocks.TakeAsync(MasterConnection, MasterLocks.LifecycleOf(_world.B.Id), wait: true, token))
        {
            backup = provisioning.BackupAsync(_world.B.Id, token);
            await Task.Delay(TimeSpan.FromMilliseconds(300), token);
            Assert.False(backup.IsCompleted);

            // What the holder did: the organization is being deleted.
            var b = _world.Master.Organizations.Single(o => o.Id == _world.B.Id);
            b.Suspend();
            b.BeginDeletion();
            _world.Master.SaveChanges();
        }

        Assert.Contains("Deleting", (await Assert.ThrowsAsync<InvalidOperationException>(() => backup)).Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => provisioning.BackupAsync(Guid.NewGuid(), token));

        // A restore reads the state under the lock too: A is active, so nothing is read from the folder.
        await Assert.ThrowsAsync<ODC.SharedKernel.Domain.DomainException>(() => provisioning.RestoreAsync(_world.A.Id, Path.Combine(Path.GetTempPath(), "odc-no-backup"), token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => provisioning.RestoreAsync(Guid.NewGuid(), Path.GetTempPath(), token));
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
            Options.Create(new OrganizationOptions())));
        services.AddSingleton(new MasterDatabase("Host=organizations.invalid;Database=odc;Username=odc;Password=none", new DatabaseOptions()));
        services.AddSingleton<OrganizationDatabaseAdmin>();
        services.AddSingleton<FileKeys>();
        services.AddSingleton(Options.Create(new StorageOptions()));
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Development });
        services.AddScoped<OrganizationProvisioning>();
        services.AddSingleton<OrganizationCreationQueue>();
        services.AddSingleton<AuditArchives>();
        services.AddSingleton<OrganizationBackups>();
    }

    /// <summary>
    /// Builds the services of a user with the real provisioning.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="identity">A scripted identity service, if the test reads its calls.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(ODC.Platform.Shared.Domain.Users.User user, ScriptedIdentity? identity = null)
        => _world.As(user, services =>
        {
            identity?.Register(services);
            AddProvisioning(services);
        });

    /// <summary>
    /// Reads the state of an organization from the registry.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <returns>The state.</returns>
    private OrganizationState State(Guid id) => _world.Master.Organizations.AsNoTracking().Single(o => o.Id == id).State;
}
