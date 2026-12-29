using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.People.Audit.Queries.GetAuditEntry;
using ODC.Modules.People.Audit.Queries.ListAuditEntries;
using ODC.Modules.People.Audit.Services;
using ODC.Modules.People.Structure.Units.Commands.UpdateUnit;
using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Commands.ResetUserAuthenticator;
using ODC.Modules.People.Users.Commands.ResetUserPassword;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Structure;

/// <summary>
/// What an organization's administrator must not reach beyond it (review C2, C3, I4, L8): accounts that also work in
/// another organization, the audit trails of the others and the platform, platform-wide permissions, the last platform
/// administrator and the organization's code.
/// </summary>
public sealed class OrganizationBoundaryTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationBoundaryTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public OrganizationBoundaryTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task An_account_that_also_works_in_another_organization_is_changed_as_a_whole_only_by_a_platform_administrator()
    {
        // Its position in B lives in B's database: only the master's membership tells.
        var person = _world.AddPerson("both@example.com", (_world.AHr, _world.Employee, true));
        _world.WorksElsewhere(person, _world.B.Id);
        var hr = _world.As(_world.HrA);

        var email = await hr.SendAsync(new UpdateUserCommand(person.Id, Command(person, "taken@example.com", new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true))));
        var block = await hr.SendAsync(new SetUserStatusCommand(person.Id, false));
        var password = await hr.SendAsync(new ResetUserPasswordCommand(person.Id));
        var authenticator = await hr.SendAsync(new ResetUserAuthenticatorCommand(person.Id));
        var positions = await hr.SendAsync(new UpdateUserCommand(person.Id, Command(person, person.Email!, new PositionInputDto(_world.AHr.Id, _world.Employee.Id, "Інша посада", true))));

        Assert.Equal(ErrorType.Forbidden, email.Failure());
        Assert.Equal(ErrorType.Forbidden, block.Failure());
        Assert.Equal(ErrorType.Forbidden, password.Failure());
        Assert.Equal(ErrorType.Forbidden, authenticator.Failure());
        Assert.True(positions.IsSuccess);
        Assert.Equal("both@example.com", _world.Master.Users.Single(u => u.Id == person.Id).Email);

        var admin = _world.As(_world.Admin);
        Assert.True((await admin.SendAsync(new SetUserStatusCommand(person.Id, false))).IsSuccess);
    }

    [Fact]
    public async Task An_import_does_not_rewrite_an_account_that_works_elsewhere()
    {
        var person = _world.AddPerson("both@example.com", (_world.AHr, _world.Employee, true));
        _world.WorksElsewhere(person, _world.B.Id);
        _world.SheetRows = [new UserSheetRow(2, "both@example.com", "Чужий", "Акаунт", null, null, "A-HR", _world.Employee.Code, null, null)];

        var report = (await _world.As(_world.HrA).SendAsync(new ImportUsersCommand(new FileUpload(Stream.Null, "users.xlsx", "application/octet-stream", 1), false))).Ok();

        Assert.False(report.Applied);
        Assert.Single(report.Errors);
        Assert.Equal("Тест", _world.Master.Users.Single(u => u.Id == person.Id).LastName);
    }

    [Fact]
    public async Task An_organizations_auditor_reads_only_its_own_trail()
    {
        var auditor = _world.AddPerson("auditor@example.com", (_world.AHr, _world.AddRole("auditor", Permissions.Audit.View), true));
        _world.Master.AuditEntries.Add(new AuditEntry(DateTimeOffset.UtcNow, AuditActions.SignIn, null, "Платформа", null, null, "Вхід платформного адміністратора", "10.0.0.9"));
        _world.Master.SaveChanges();
        _world.Db.AuditEntries.Add(new AuditEntry(DateTimeOffset.UtcNow, AuditActions.DocumentCreated, null, "Працівник A", null, null, "Документ A", "10.0.0.1"));
        _world.Db.SaveChanges();
        var services = _world.As(auditor);

        var own = (await services.SendAsync(new ListAuditEntriesQuery())).Ok();
        var platform = await services.SendAsync(new ListAuditEntriesQuery { Trail = AuditLog.PlatformTrail });
        var other = await services.SendAsync(new ListAuditEntriesQuery { Trail = _world.B.Code });

        Assert.Equal("Документ A", Assert.Single(own.Items).Details);
        Assert.Equal(ErrorType.NotFound, platform.Failure());
        Assert.Equal(ErrorType.NotFound, other.Failure());

        var every = (await _world.As(_world.Admin).SendAsync(new ListAuditEntriesQuery())).Ok();
        Assert.Equal(2, every.TotalCount);
    }

    [Fact]
    public async Task An_auditor_of_an_organization_coded_as_the_platform_reads_only_its_own_trail()
    {
        // Review TEN-N2: the code of the organization was read as the word that selects the platform's trail. No new
        // organization gets such a code; one registered before keeps it.
        var auditor = _world.AddPerson("auditor@example.com", (_world.AHr, _world.AddRole("auditor", Permissions.Audit.View), true));
        _world.Master.Organizations.Single(o => o.Id == _world.A.Id).Rename("PLATFORM", "Платформа", null);
        _world.Master.AuditEntries.Add(new AuditEntry(DateTimeOffset.UtcNow, AuditActions.SignIn, null, "Платформа", null, null, "Вхід платформного адміністратора", "10.0.0.9"));
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        _world.Db.AuditEntries.Add(new AuditEntry(DateTimeOffset.UtcNow, AuditActions.DocumentCreated, null, "Працівник A", null, null, "Документ A", "10.0.0.1"));
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var world = _world;
        var services = _world.As(auditor, added =>
        {
            var organization = new OrganizationContext();
            organization.Enter(new Organization(world.A.Id, "PLATFORM", "Платформа", "odc_tests_org_a"), OrganizationAccess.Member);
            added.AddSingleton(organization);
        });

        foreach (var trail in new[] { null, "platform", "PLATFORM" })
        {
            // The reads themselves are recorded there too, so the trail is more than the one entry.
            var own = (await services.SendAsync(new ListAuditEntriesQuery { Trail = trail })).Ok();
            Assert.Contains(own.Items, static e => e.Details == "Документ A");
            Assert.DoesNotContain(own.Items, static e => e.Details == "Вхід платформного адміністратора");
        }

        // One entry alike: the word opens the organization's own, never another entry of the platform's.
        var ownEntry = await _world.Db.AuditEntries.AsNoTracking().SingleAsync(static e => e.Details == "Документ A", TestContext.Current.CancellationToken);
        var platformEntry = await _world.Master.AuditEntries.AsNoTracking().SingleAsync(static e => e.Details == "Вхід платформного адміністратора", TestContext.Current.CancellationToken);
        Assert.Equal("Документ A", (await services.SendAsync(new GetAuditEntryQuery("platform", ownEntry.Id))).Ok().Details);
        Assert.Equal(ErrorType.NotFound, (await services.SendAsync(new GetAuditEntryQuery("platform", platformEntry.Id))).Failure());

        // For a platform administrator the word still selects the platform's trail.
        var platform = (await _world.As(_world.Admin).SendAsync(new ListAuditEntriesQuery { Trail = "platform" })).Ok();
        Assert.Contains(platform.Items, static e => e.Details == "Вхід платформного адміністратора");
        Assert.DoesNotContain(platform.Items, static e => e.Details == "Документ A");
    }

    [Fact]
    public async Task An_organizations_auditor_sees_in_its_trail_who_read_it()
    {
        var auditor = _world.AddPerson("auditor@example.com", (_world.AHr, _world.AddRole("auditor", Permissions.Audit.View), true));
        var services = _world.As(auditor);

        (await services.SendAsync(new ListAuditEntriesQuery())).Ok();
        (await services.SendAsync(new ListAuditEntriesQuery { Search = "Шевченко" })).Ok();

        // The reads stay out of the rest of the trail, in its own category, and never name the searched text.
        Assert.Empty((await services.SendAsync(new ListAuditEntriesQuery())).Ok().Items);
        var reads = (await services.SendAsync(new ListAuditEntriesQuery { Action = AuditActions.AuditViewed })).Ok();
        Assert.Equal(3, reads.TotalCount);
        Assert.All(reads.Items, e =>
        {
            Assert.Equal(auditor.Id, e.UserId);
            Assert.Equal(_world.A.Code, e.OrganizationCode, ignoreCase: true);
            Assert.StartsWith($"Журнал: {_world.A.Code};", e.Details, StringComparison.OrdinalIgnoreCase);
        });
        Assert.DoesNotContain(reads.Items, static e => e.Details!.Contains("Шевченко", StringComparison.Ordinal));
        Assert.Single(reads.Items, static e => e.Details!.Contains("пошук: так", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_platform_wide_permission_is_handed_out_only_by_a_holder_of_roles_manage()
    {
        // This administrator of users also handles the support requests, yet may not make others handle them.
        var desk = _world.AddRole("hr-desk", Permissions.Users.View, Permissions.Users.Manage, Permissions.Tickets.Manage, Permissions.Documents.View);
        var manager = _world.AddPerson("desk@example.com", (_world.AHr, desk, true));

        var result = await _world.As(manager).SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, _world.EmployeeA.Email!, new PositionInputDto(_world.AHr.Id, _world.HelpDesk.Id, null, true))));

        Assert.Equal(ErrorType.Forbidden, result.Failure());

        // Neither the news of the cabinet, which every organization reads.
        var editors = _world.AddRole("editors", Permissions.News.Manage);
        var editor = _world.AddPerson("editor@example.com", (_world.AHr, _world.AddRole("hr-editor", Permissions.Users.View, Permissions.Users.Manage, Permissions.News.Manage, Permissions.Documents.View, Permissions.Chats.Use), true));
        var news = await _world.As(editor).SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, _world.EmployeeA.Email!, new PositionInputDto(_world.AHr.Id, editors.Id, null, true))));

        Assert.Equal(ErrorType.Forbidden, news.Failure());
    }

    [Fact]
    public async Task The_last_platform_administrator_keeps_the_administrators_position()
    {
        // The test cabinet keeps both organizations in one database, so B would answer with the staff of A.
        _world.Master.Organizations.Single(o => o.Id == _world.B.Id).Suspend();
        _world.Admin.PasswordHash = "hash";
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await _world.As(_world.Admin).SendAsync(new UpdateUserCommand(_world.Admin.Id, Command(_world.Admin, _world.Admin.Email!, new PositionInputDto(_world.A.Id, _world.Employee.Id, null, true))));

        Assert.Equal((ErrorType.Validation, PlatformAdministrators.LastAdministratorCode), (result.Failure(), result.Error?.Code));
        Assert.Contains(_world.PositionsOf(_world.Admin), p => p.RoleId == _world.Administrator.Id);
    }

    [Fact]
    public async Task Only_a_platform_administrator_changes_an_organizations_code()
    {
        var structure = _world.AddRole("structure-admin", Permissions.Structure.View, Permissions.Structure.Manage);
        var steward = _world.AddPerson("structure@example.com", (_world.AHr, structure, true));

        var recoded = await _world.As(steward).SendAsync(new UpdateUnitCommand(_world.A.Id, Unit("A-NEW")));
        var renamed = await _world.As(steward).SendAsync(new UpdateUnitCommand(_world.A.Id, Unit("A") with { Name = "Нова назва" }));
        var byAdmin = await _world.As(_world.Admin).SendAsync(new UpdateUnitCommand(_world.A.Id, Unit("A-NEW")));

        Assert.Equal(ErrorType.Forbidden, recoded.Failure());
        Assert.True(renamed.IsSuccess);
        Assert.True(byAdmin.IsSuccess);
    }

    [Fact]
    public async Task A_person_who_leaves_is_announced_with_the_moment_and_loses_every_admission_of_the_organization()
    {
        // A guest signer of A first, then hired there (review R2-T01: that admission must not outlive the job).
        var person = _world.AddPerson("hired@example.com", (_world.AHr, _world.Employee, true));
        _world.Master.Participations.Add(new Participation(person.Id, _world.A.Id, DateTimeOffset.UtcNow, admitted: true));
        _world.Master.Memberships.Add(new Membership(person.Id, _world.A.Id, DateTimeOffset.UtcNow));
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.True((await _world.As(_world.Admin).SendAsync(new UpdateUserCommand(person.Id, Command(person, person.Email!)))).IsSuccess);

        var member = await _world.Db.Members.AsNoTracking().SingleAsync(m => m.Id == person.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(member.LeftAt);
        Assert.False(await _world.Master.Memberships.AnyAsync(m => m.UserId == person.Id, TestContext.Current.CancellationToken));
        Assert.False((await _world.Master.Participations.AsNoTracking().SingleAsync(p => p.UserId == person.Id, TestContext.Current.CancellationToken)).Admitted);
    }

    /// <summary>
    /// Builds an update command.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="email">The e-mail to save.</param>
    /// <param name="positions">The positions.</param>
    /// <returns>The command.</returns>
    private static UserFormDto Command(User user, string email, params PositionInputDto[] positions)
        => new(email, user.LastName, user.FirstName, user.MiddleName, user.PhoneNumber, positions, [], []);

    /// <summary>
    /// Builds the data of organization A's root unit.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The data.</returns>
    private UnitFormDto Unit(string code) => new(code, _world.A.Name, null, _world.OrganizationType.Id, null, 0, IsActive: true);
}
