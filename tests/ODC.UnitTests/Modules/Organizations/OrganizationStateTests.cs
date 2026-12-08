using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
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
        services.AddSingleton<OrganizationDatabaseAdmin>();
        services.AddSingleton<FileKeys>();
        services.AddSingleton(Options.Create(new StorageOptions()));
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Development });
        services.AddScoped<OrganizationProvisioning>();
        services.AddSingleton<OrganizationCreationQueue>();
        services.AddScoped<AuditTrailArchive>();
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
