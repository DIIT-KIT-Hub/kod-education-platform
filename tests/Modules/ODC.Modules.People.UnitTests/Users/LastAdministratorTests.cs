using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.People.Roles.Commands.UpdateRole;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Commands.ResetUserPassword;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// Every path of the administration that could take the last administrator of the platform away asks the rule of
/// <see cref="PlatformAdministrators"/> (audit finding TEN-03): positions and individual permissions on the card, an
/// import, blocking, a password reset, a role's permissions. Who counts as an administrator is in
/// <c>PlatformAdministratorsTests</c> of the platform, the suspension of an organization in <c>OrganizationStateTests</c>.
/// </summary>
public sealed class LastAdministratorTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A and B; the only administrator who can sign in is <see cref="_deputy"/>.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The only administrator of the platform: by a role that grants the permission, not the administrator's own.
    /// </summary>
    private readonly User _deputy;

    /// <summary>
    /// The role of <see cref="_deputy"/>.
    /// </summary>
    private readonly ODC.Platform.Shared.Domain.Access.Role _role;

    /// <summary>
    /// Initializes a new instance of the <see cref="LastAdministratorTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public LastAdministratorTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);

        // The test cabinet keeps both organizations in one database, so B would answer with the staff of A.
        _world.Master.Organizations.Single(o => o.Id == _world.B.Id).Suspend();
        _world.Master.SaveChanges();
        _role = _world.AddRole("deputy", Permissions.Administration.AllOrganizations, Permissions.Users.View);
        _deputy = _world.AddPerson("deputy@example.com", (_world.AHr, _role, true));
        CanSignIn(_deputy);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_card_takes_neither_the_position_nor_the_permission_from_the_last_administrator()
    {
        // The administrator who asks awaits activation in this cabinet (no password), so they are nobody who stays.
        var admin = _world.As(_world.Admin);

        var moved = await admin.SendAsync(new UpdateUserCommand(_deputy.Id, Card(_deputy, [Position(_world.Employee.Id)])));
        var denied = await admin.SendAsync(new UpdateUserCommand(_deputy.Id, Card(_deputy, [Position(_role.Id)]) with { DeniedPermissions = [Permissions.Administration.AllOrganizations] }));
        var none = await admin.SendAsync(new UpdateUserCommand(_deputy.Id, Card(_deputy, [])));

        Assert.All([moved, denied, none], AssertLast);
        Assert.Equal([_role.Id], _world.Db.StaffPositions.AsNoTracking().Where(p => p.UserId == _deputy.Id).Select(static p => p.RoleId).ToList());
        Assert.False(_world.Db.UserPermissionOverrides.AsNoTracking().Any(o => o.UserId == _deputy.Id));

        // The individual permission instead of the role is as good.
        Assert.True((await admin.SendAsync(new UpdateUserCommand(_deputy.Id, Card(_deputy, [Position(_world.Employee.Id)]) with { GrantedPermissions = [Permissions.Administration.AllOrganizations] }))).IsSuccess);
        AssertLast(await admin.SendAsync(new UpdateUserCommand(_deputy.Id, Card(_deputy, [Position(_world.Employee.Id)]))));

        // Once somebody else administers the platform, it goes.
        CanSignIn(_world.Admin);
        Assert.True((await admin.SendAsync(new UpdateUserCommand(_deputy.Id, Card(_deputy, [Position(_world.Employee.Id)])))).IsSuccess);
    }

    [Fact]
    public async Task The_last_administrator_is_neither_blocked_nor_left_without_a_password()
    {
        var admin = _world.As(_world.Admin);

        AssertLast(await admin.SendAsync(new SetUserStatusCommand(_deputy.Id, false)));
        AssertLast(await admin.SendAsync(new ResetUserPasswordCommand(_deputy.Id)));
        var kept = await _world.Master.Users.AsNoTracking().SingleAsync(u => u.Id == _deputy.Id, Token);
        Assert.Equal((true, "hash"), (kept.IsActive, kept.PasswordHash));

        CanSignIn(_world.Admin);
        Assert.True((await admin.SendAsync(new ResetUserPasswordCommand(_deputy.Id))).IsSuccess);
        Assert.True((await admin.SendAsync(new SetUserStatusCommand(_deputy.Id, false))).IsSuccess);
        Assert.True((await admin.SendAsync(new SetUserStatusCommand(_deputy.Id, true))).IsSuccess);
    }

    [Fact]
    public async Task An_import_neither_replaces_the_positions_of_the_last_administrator_nor_blocks_them()
    {
        // Audit finding TEN-03: the import never asked.
        var admin = _world.As(_world.Admin);

        _world.SheetRows = [Row(_deputy.Email!, _world.Employee.Code, null), Row("new@example.com", _world.Employee.Code, null)];
        AssertLast(await admin.SendAsync(new ImportUsersCommand(File(), DryRun: false)));
        _world.SheetRows = [Row(_deputy.Email!, _role.Code, "Заблокований")];
        AssertLast(await admin.SendAsync(new ImportUsersCommand(File(), DryRun: false)));

        Assert.False(await _world.Master.Users.AnyAsync(static u => u.Email == "new@example.com", Token));
        Assert.True((await _world.Master.Users.AsNoTracking().SingleAsync(u => u.Id == _deputy.Id, Token)).IsActive);
        Assert.Equal([_role.Id], _world.Db.StaffPositions.AsNoTracking().Where(p => p.UserId == _deputy.Id).Select(static p => p.RoleId).ToList());

        _world.SheetRows = [Row(_deputy.Email!, _role.Code, null), Row("new@example.com", _world.Employee.Code, null)];
        Assert.True((await admin.SendAsync(new ImportUsersCommand(File(), DryRun: false))).Ok().Applied);
    }

    [Fact]
    public async Task An_import_waits_for_no_other_change_of_rights_unless_it_changes_an_administrator()
    {
        // Review R2-C03: an import of anybody who exists held the lock of the administrators from its start to its end.
        var admin = _world.As(_world.Admin);
        admin.Get<PlatformAdministrators>().RequestWait = TimeSpan.FromMilliseconds(200);
        await using (await MasterLocks.TakeAsync(_world.Master.Database.GetConnectionString()!, MasterLocks.PlatformAdministrators, wait: true, Token))
        {
            _world.SheetRows =
            [
                Row(_world.EmployeeA.Email!, _world.Employee.Code, null),
                Row(_world.EmployeeS.Email!, _world.Employee.Code, "Заблокований"),
                Row("new@example.com", _world.Employee.Code, null),
            ];
            Assert.True((await admin.SendAsync(new ImportUsersCommand(File(), DryRun: false))).Ok().Applied);

            // A trial run and a file with an error change nobody, an administrator neither.
            _world.SheetRows = [Row(_deputy.Email!, _world.Employee.Code, null)];
            Assert.Empty((await admin.SendAsync(new ImportUsersCommand(File(), DryRun: true))).Ok().Errors);
            _world.SheetRows = [Row(_deputy.Email!, _world.Employee.Code, null), Row("wrong@example.com", "no-such-role", null)];
            Assert.Single((await admin.SendAsync(new ImportUsersCommand(File(), DryRun: false))).Ok().Errors);

            foreach (var row in new[] { Row(_deputy.Email!, _world.Employee.Code, null), Row(_deputy.Email!, _role.Code, "Заблокований") })
            {
                _world.SheetRows = [row];
                var busy = await admin.SendAsync(new ImportUsersCommand(File(), DryRun: false));
                Assert.Equal((ErrorType.Conflict, PlatformAdministrators.BusyCode), (busy.Failure(), busy.Error?.Code));
            }
        }

        _world.SheetRows = [Row(_deputy.Email!, _world.Employee.Code, null)];
        AssertLast(await admin.SendAsync(new ImportUsersCommand(File(), DryRun: false)));
    }

    [Fact]
    public async Task An_import_that_changes_an_administrator_gives_the_lock_back_once_it_is_saved()
    {
        CanSignIn(_world.Admin);
        var free = false;
        var outbox = new WatchedOutbox
        {
            // The invitations come last, when everything is saved.
            Enqueued = () => free = IsLockFree(),
        };
        _world.SheetRows = [Row(_deputy.Email!, _world.Employee.Code, null), Row("new@example.com", _world.Employee.Code, null)];

        var report = await _world.As(_world.Admin, services => services.AddSingleton<IEmailOutbox>(outbox)).SendAsync(new ImportUsersCommand(File(), DryRun: false));

        Assert.True(report.Ok().Applied);
        Assert.True(free);
        Assert.Equal([_world.Employee.Id], _world.Db.StaffPositions.AsNoTracking().Where(p => p.UserId == _deputy.Id).Select(static p => p.RoleId).ToList());
    }

    [Fact]
    public async Task An_account_made_an_administrator_during_an_import_keeps_the_positions_it_was_given()
    {
        // Review R2-C03: the import began without the lock, since nobody in its file administered the platform; by the time
        // it writes the positions somebody does, and may be the only one left.
        var waiting = _world.AddPerson("waiting@example.com", (_world.AHr, _world.Employee, true));
        waiting.SetActive(false);
        await _world.Master.SaveChangesAsync(Token);
        var outbox = new WatchedOutbox
        {
            Enqueued = () =>
            {
                // The call to the unblocked account is queued while the accounts are being saved.
                var member = _world.Db.Members.Include(static m => m.Positions).Single(m => m.Id == _world.EmployeeA.Id);
                member.SetPositions([(_world.AHr.Id, _role.Id, null, true)]);
                _world.Db.SaveChanges();
            },
        };
        _world.SheetRows = [Row(waiting.Email!, _world.Employee.Code, "Активний"), Row(_world.EmployeeA.Email!, _world.Employee.Code, null), Row("new@example.com", _world.Employee.Code, null)];

        var result = await _world.As(_world.Admin, services => services.AddSingleton<IEmailOutbox>(outbox)).SendAsync(new ImportUsersCommand(File(), DryRun: false));

        Assert.Equal((ErrorType.Validation, "Облікові записи щойно змінилися: імпортуйте файл ще раз."), (result.Failure(), result.Error?.Message));
        Assert.Equal([_role.Id], _world.Db.StaffPositions.AsNoTracking().Where(p => p.UserId == _world.EmployeeA.Id).Select(static p => p.RoleId).ToList());
        Assert.False(await _world.Master.Users.AsNoTracking().AnyAsync(static u => u.Email == "new@example.com", Token));
    }

    [Fact]
    public async Task An_account_made_an_administrator_during_an_import_is_not_blocked_by_it()
    {
        // Review R2-D05: the import asked again only about the people whose positions it replaces, and only after the
        // accounts were committed, so whoever a row merely blocks stayed blocked, the platform's only administrator too.
        var waiting = _world.AddPerson("waiting@example.com", (_world.AHr, _world.Employee, true));
        waiting.SetActive(false);
        await _world.Master.SaveChangesAsync(Token);
        var outbox = new WatchedOutbox
        {
            Enqueued = () =>
            {
                // The call to the unblocked account is queued inside the transaction of the accounts.
                var member = _world.Db.Members.Include(static m => m.Positions).Single(m => m.Id == _world.EmployeeA.Id);
                member.SetPositions([(_world.AHr.Id, _role.Id, null, true)]);
                _world.Db.SaveChanges();
            },
        };
        _world.SheetRows =
        [
            Row(waiting.Email!, _world.Employee.Code, "Активний"),
            Row(_world.EmployeeA.Email!, _world.Employee.Code, "Заблокований") with { UnitCode = null, RoleCode = null },
        ];

        var result = await _world.As(_world.Admin, services => services.AddSingleton<IEmailOutbox>(outbox)).SendAsync(new ImportUsersCommand(File(), DryRun: false));

        Assert.Equal((ErrorType.Validation, "Облікові записи щойно змінилися: імпортуйте файл ще раз."), (result.Failure(), result.Error?.Message));

        // Rolled back whole: neither the block nor the unblocking of the other row stands.
        Assert.True((await _world.Master.Users.AsNoTracking().SingleAsync(u => u.Id == _world.EmployeeA.Id, Token)).IsActive);
        Assert.False((await _world.Master.Users.AsNoTracking().SingleAsync(u => u.Id == waiting.Id, Token)).IsActive);
    }

    [Fact]
    public async Task A_role_keeps_the_permission_the_last_administrator_holds_by_it()
    {
        // Audit finding TEN-03: the editor of roles never asked.
        var admin = _world.As(_world.Admin);
        var stripped = new UpdateRoleCommand(_role.Id, new RoleFormDto(_role.Code, _role.Name, null, [Permissions.Users.View], IsLeadership: false));

        AssertLast(await admin.SendAsync(stripped));
        Assert.Contains(_world.Master.Roles.AsNoTracking().Include(static r => r.Permissions).Single(r => r.Id == _role.Id).Permissions, static p => p.ClaimValue == Permissions.Administration.AllOrganizations);

        CanSignIn(_world.Admin);
        Assert.True((await admin.SendAsync(stripped)).IsSuccess);
    }

    [Fact]
    public async Task A_silent_organization_refuses_the_change_and_another_change_under_way_keeps_it_waiting()
    {
        _world.WorksElsewhere(_deputy, _world.A.Id);
        var silent = _world.As(_world.Admin, static services => services.AddSingleton<IAcrossOrganizations>(static provider => new SingleOrganization(provider) { DatabaseOf = static _ => null }));
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => silent.SendAsync(new SetUserStatusCommand(_deputy.Id, false)));

        var admin = _world.As(_world.Admin);
        admin.Get<PlatformAdministrators>().RequestWait = TimeSpan.FromMilliseconds(200);
        await using (await MasterLocks.TakeAsync(_world.Master.Database.GetConnectionString()!, MasterLocks.PlatformAdministrators, wait: true, Token))
        {
            var busy = await admin.SendAsync(new SetUserStatusCommand(_deputy.Id, false));
            Assert.Equal((ErrorType.Conflict, PlatformAdministrators.BusyCode), (busy.Failure(), busy.Error?.Code));

            // Unblocking takes nobody away and waits for nothing.
            Assert.True((await admin.SendAsync(new SetUserStatusCommand(_world.EmployeeB.Id, true))).IsSuccess);
        }

        AssertLast(await admin.SendAsync(new SetUserStatusCommand(_deputy.Id, false)));
    }

    /// <summary>
    /// Asserts that a change was refused because it would take the last administrator away.
    /// </summary>
    /// <param name="result">The answer.</param>
    private static void AssertLast(Result result) => Assert.Equal((ErrorType.Validation, PlatformAdministrators.LastAdministratorCode), (result.Failure(), result.Error?.Code));

    /// <summary>
    /// Asserts that a change was refused because it would take the last administrator away.
    /// </summary>
    /// <param name="result">The answer.</param>
    private static void AssertLast(Result<UserImportReportDto> result) => Assert.Equal((ErrorType.Validation, PlatformAdministrators.LastAdministratorCode), (result.Failure(), result.Error?.Code));

    /// <summary>
    /// The card of an account as it is, with other positions.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="positions">The positions.</param>
    /// <returns>The card.</returns>
    private static UserFormDto Card(User user, PositionInputDto[] positions) => new(user.Email!, user.LastName, user.FirstName, user.MiddleName, user.PhoneNumber, positions, [], []);

    /// <summary>
    /// The file of an import; its rows come from the fake spreadsheet.
    /// </summary>
    /// <returns>The file.</returns>
    private static FileUpload File() => new(Stream.Null, "users.xlsx", "application/octet-stream", 1);

    /// <summary>
    /// A row of an import with a position in the HR division of A.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="role">The code of the role.</param>
    /// <param name="status">The status.</param>
    /// <returns>The row.</returns>
    private static UserSheetRow Row(string email, string role, string? status) => new(2, email, "Імпорт", "Тест", null, null, "A-HR", role, null, status);

    /// <summary>
    /// A position in the HR division of A.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns>The position.</returns>
    private PositionInputDto Position(Guid role) => new(_world.AHr.Id, role, null, true);

    /// <summary>
    /// Gives an account a password.
    /// </summary>
    /// <param name="user">The account.</param>
    private void CanSignIn(User user)
    {
        user.PasswordHash = "hash";
        _world.Master.SaveChanges();
    }

    /// <summary>
    /// Whether another change could take the lock of the platform's administrators now.
    /// </summary>
    /// <returns>Whether the lock is free.</returns>
    private bool IsLockFree()
    {
        var connection = _world.Master.Database.GetConnectionString()!;
        return Task.Run(async () =>
        {
            await using var taken = await MasterLocks.TakeAsync(connection, MasterLocks.PlatformAdministrators, TimeSpan.FromSeconds(1), Token);
            return taken is not null;
        }).GetAwaiter().GetResult();
    }

    /// <summary>
    /// An outbox that lets a test act while an import queues its e-mails.
    /// </summary>
    private sealed class WatchedOutbox : IEmailOutbox
    {
        /// <summary>
        /// Gets what happens when an e-mail is queued: a call to an unblocked account in the save of the accounts, an invitation
        /// in the last one.
        /// </summary>
        public Action? Enqueued { get; init; }

        /// <inheritdoc />
        public bool IsEnabled => true;

        /// <inheritdoc />
        public void Enqueue(EmailMessage message) => Enqueued?.Invoke();

        /// <inheritdoc />
        public void Discard()
        {
            // Nothing is kept.
        }

        /// <inheritdoc />
        public Task SendAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
