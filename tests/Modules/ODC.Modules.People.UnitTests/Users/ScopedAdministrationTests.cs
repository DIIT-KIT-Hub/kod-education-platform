using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.People.Structure.Units.Commands.CreateUnit;
using ODC.Modules.People.Structure.Units.Commands.UpdateUnit;
using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Structure.Units.Queries.GetUnit;
using ODC.Modules.People.Structure.Units.Queries.ListUnitOptions;
using ODC.Modules.People.Structure.Units.Queries.ListUnits;
using ODC.Modules.People.Users.Commands.CreateUser;
using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Commands.ResetUserAuthenticator;
using ODC.Modules.People.Users.Commands.ResetUserPassword;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Options;
using ODC.Modules.People.Users.Queries.GetUser;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Security;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// Administration scoped to the organizations of the administrator's positions (editing, export, import) on PostgreSQL:
/// the unique indexes, transactions and translated queries of the real provider.
/// </summary>
public sealed class ScopedAdministrationTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopedAdministrationTests"/> class on emptied PostgreSQL test databases (the in-memory
    /// provider ignores transactions, unique indexes and <c>xmin</c>, and runs queries PostgreSQL cannot translate).
    /// </summary>
    /// <param name="database">The test databases.</param>
    public ScopedAdministrationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void Scope_covers_every_unit_or_only_its_own()
    {
        Guid inside = Guid.NewGuid(), outside = Guid.NewGuid();
        var scope = AdministrationScope.Of(new HashSet<Guid> { inside });

        Assert.True(AdministrationScope.Cabinet.Covers([]));
        Assert.False(scope.Covers([]));
        Assert.True(scope.Covers([inside]));
        Assert.False(scope.Covers([inside, outside]));
        Assert.True(scope.Overlaps([inside, outside]));
        Assert.False(scope.Overlaps([]));
        Assert.False(AdministrationScope.None.Contains(inside));
    }

    [Fact]
    public async Task Administrative_permissions_apply_only_in_the_organizations_where_a_position_grants_them()
    {
        var scope = await _world.As(_world.HrA).Scope.GetAdministrationScopeAsync(Permissions.Users.Manage, CancellationToken.None);

        // The HR position in A covers A with its nested subsidiary S; the employee position in B grants nothing there.
        Assert.False(scope.IsCabinetWide);
        Assert.True(scope.Contains(_world.A.Id));
        Assert.True(scope.Contains(_world.SDev.Id));
        Assert.False(scope.Contains(_world.B.Id));
        Assert.False(scope.Contains(_world.BProj.Id));
    }

    [Fact]
    public async Task System_administrators_administer_the_whole_cabinet()
    {
        var services = _world.As(_world.Admin);

        var scope = await services.Scope.GetAdministrationScopeAsync(Permissions.Users.Manage, CancellationToken.None);
        var users = await services.SendAsync(new ListUsersQuery(new UserFilterDto { PageSize = 100 }));

        Assert.True(scope.IsCabinetWide);
        Assert.Contains(users.Ok().Items, u => u.Id == _world.EmployeeB.Id);
    }

    [Fact]
    public async Task Without_the_permission_the_scope_is_empty()
    {
        var scope = await _world.As(_world.EmployeeA).Scope.GetAdministrationScopeAsync(Permissions.Users.View, CancellationToken.None);

        Assert.Same(AdministrationScope.None, scope);
    }

    [Fact]
    public async Task Hr_of_one_organization_lists_only_its_accounts()
    {
        var result = await _world.As(_world.HrA).SendAsync(new ListUsersQuery(new UserFilterDto { PageSize = 100 }));

        var ids = result.Ok().Items.Select(static u => u.Id).ToHashSet();
        Assert.Contains(_world.EmployeeA.Id, ids);
        Assert.Contains(_world.EmployeeS.Id, ids);
        Assert.Contains(_world.Shared.Id, ids);
        Assert.DoesNotContain(_world.EmployeeB.Id, ids);
    }

    [Fact]
    public async Task Shared_accounts_show_the_position_in_the_administrators_organization()
    {
        var result = await _world.As(_world.HrA).SendAsync(new ListUsersQuery(new UserFilterDto { Search = "shared" }));

        Assert.Equal(_world.AHr.Name, Assert.Single(result.Ok().Items).Unit);
    }

    [Theory]
    [InlineData("Тест shared")]
    [InlineData("shared  тест")]
    [InlineData("Тест shared@example.com")]
    public async Task Accounts_are_searched_by_the_last_and_the_first_name_together(string term)
    {
        var hr = _world.As(_world.HrA);

        var found = (await hr.SendAsync(new ListUsersQuery(new UserFilterDto { Search = term }))).Ok();
        var nobody = (await hr.SendAsync(new ListUsersQuery(new UserFilterDto { Search = "Тест невідомий" }))).Ok();

        Assert.Equal(_world.Shared.Id, Assert.Single(found.Items).Id);
        Assert.Empty(nobody.Items);
    }

    [Fact]
    public async Task Unit_filter_includes_nested_units()
    {
        var result = await _world.As(_world.Admin).SendAsync(new ListUsersQuery(new UserFilterDto { UnitId = _world.S.Id }));

        Assert.Equal(_world.EmployeeS.Id, Assert.Single(result.Ok().Items).Id);
    }

    [Fact]
    public async Task Hr_of_one_organization_cannot_open_or_change_accounts_of_another()
    {
        var users = _world.As(_world.HrA);

        var details = await users.SendAsync(new GetUserQuery(_world.EmployeeB.Id));
        var update = await users.SendAsync(new UpdateUserCommand(_world.EmployeeB.Id, Command(_world.EmployeeB, new PositionInputDto(_world.BProj.Id, _world.Employee.Id, "Змінено", true))));
        var block = await users.SendAsync(new SetUserStatusCommand(_world.EmployeeB.Id, false));
        var password = await users.SendAsync(new ResetUserPasswordCommand(_world.EmployeeB.Id));

        Assert.Equal(ErrorType.NotFound, details.Failure());
        Assert.Equal(ErrorType.NotFound, update.Failure());
        Assert.Equal(ErrorType.NotFound, block.Failure());
        Assert.Equal(ErrorType.NotFound, password.Failure());
    }

    [Fact]
    public async Task Positions_can_be_assigned_only_in_own_organizations()
    {
        var users = _world.As(_world.HrA);

        var foreign = await users.SendAsync(new CreateUserCommand(NewUser("new.b@example.com", new PositionInputDto(_world.BProj.Id, _world.Employee.Id, null, true))));
        var none = await users.SendAsync(new CreateUserCommand(NewUser("new.none@example.com")));
        var own = await users.SendAsync(new CreateUserCommand(NewUser("new.s@example.com", new PositionInputDto(_world.SDev.Id, _world.Employee.Id, null, true))));

        Assert.Equal(ErrorType.Forbidden, foreign.Failure());
        Assert.Equal(ErrorType.Validation, none.Failure());
        Assert.True(own.IsSuccess);
    }

    [Fact]
    public async Task A_role_is_handed_out_only_where_the_administrator_holds_its_permissions()
    {
        // Audit finding TEN-07: the HR specialist of A leads a division of the nested S, in the same database. (What a
        // position in A grants reaches S as well: administration goes down the tree, never up.)
        var lead = _world.AddRole("lead", Permissions.Documents.View, Permissions.Documents.ViewUnit);
        var viewer = _world.AddRole("viewer", Permissions.Documents.View);
        var hr = _world.AddPerson("hr.lead@example.com", (_world.A, _world.Hr, true), (_world.SDev, lead, false));

        var wider = await _world.As(hr).SendAsync(new CreateUserCommand(NewUser("lead.a@example.com", new PositionInputDto(_world.AHr.Id, lead.Id, null, true))));
        var held = await _world.As(hr).SendAsync(new CreateUserCommand(NewUser("viewer.a@example.com", new PositionInputDto(_world.AHr.Id, viewer.Id, null, true))));

        Assert.Equal(ErrorType.Forbidden, wider.Failure());
        Assert.True(held.IsSuccess);

        // The import decides alike.
        _world.SheetRows =
        [
            Row(2, "import.lead@example.com", "A-HR") with { RoleCode = lead.Code },
            Row(3, "import.viewer@example.com", "A-HR") with { RoleCode = viewer.Code },
        ];
        var report = (await _world.As(hr).SendAsync(new ImportUsersCommand(File(), true))).Ok();
        Assert.Equal(2, Assert.Single(report.Errors).Row);
    }

    [Fact]
    public async Task What_an_administrator_holds_in_a_nested_organization_gives_no_power_over_the_head_of_the_upper_one()
    {
        // Review R2-C01: the HR specialist of A also heads the nested S. Compared by the union of their positions they held
        // everything the head of A holds, so they blocked them, reset their password and saw their taxpayer number.
        var head = _world.AddRole("head", Permissions.Documents.View, Permissions.Documents.ViewUnit);
        var hr = _world.AddPerson("hr.head@example.com", (_world.AHr, _world.Hr, true), (_world.SDev, head, false));
        var headOfA = _world.AddPerson("head.a@example.com", (_world.AHr, head, true));
        var headOfS = _world.AddPerson("head.s@example.com", (_world.SDev, head, true));
        var users = _world.As(hr);
        var positionOfA = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);

        var card = (await users.SendAsync(new GetUserQuery(headOfA.Id))).Ok();
        Assert.False(card.CanEditAccount || card.CanEditPositions || card.CanManageSecurity);
        Assert.Null(card.TaxNumber);
        Assert.Null(card.TaxNumberConfirmed);
        Assert.True(card.HasTaxNumber);
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new SetUserStatusCommand(headOfA.Id, false))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new ResetUserPasswordCommand(headOfA.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new ResetUserAuthenticatorCommand(headOfA.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new UpdateUserCommand(headOfA.Id, Command(headOfA, positionOfA)))).Failure());
        Assert.True((await _world.Master.Users.AsNoTracking().SingleAsync(u => u.Id == headOfA.Id, TestContext.Current.CancellationToken)).IsActive);

        // Where they hold as much — the head of S, an ordinary employee of A — nothing changes.
        foreach (var theirs in new[] { headOfS, _world.EmployeeA })
        {
            var own = (await users.SendAsync(new GetUserQuery(theirs.Id))).Ok();
            Assert.True(own.CanEditAccount && own.CanEditPositions && own.CanManageSecurity);
            Assert.Equal(theirs.TaxNumber, own.TaxNumber);
            Assert.True((await users.SendAsync(new SetUserStatusCommand(theirs.Id, false))).IsSuccess);
        }
    }

    [Fact]
    public async Task An_import_changes_no_head_of_the_upper_organization_and_tells_nothing_of_their_number()
    {
        // Review R2-C01, the import's side: the row is refused, and a guessed number is answered like a wrong one.
        var head = _world.AddRole("head", Permissions.Documents.View, Permissions.Documents.ViewUnit);
        var hr = _world.AddPerson("hr.head@example.com", (_world.AHr, _world.Hr, true), (_world.SDev, head, false));
        var headOfA = _world.AddPerson("head.a@example.com", (_world.AHr, head, true));
        var users = _world.As(hr);

        var reports = new List<string>();
        foreach (var number in new[] { headOfA.TaxNumber!, TestTaxNumbers.Next() })
        {
            _world.SheetRows = [Row(2, headOfA.Email!, "A-HR") with { TaxNumber = number }, Row(3, "twin@example.com", "A-HR") with { TaxNumber = headOfA.TaxNumber }];
            var report = (await users.SendAsync(new ImportUsersCommand(File(), false))).Ok();
            Assert.False(report.Applied);
            reports.Add(Assert.Single(report.Errors, static e => e.Row == 2 && e.Message.Contains("більше прав", StringComparison.Ordinal)).Message);
            Assert.DoesNotContain(report.Errors, static e => e.Message == UserDirectory.TaxNumberTakenMessage);
        }

        Assert.Equal(reports[0], reports[1]);
    }

    [Fact]
    public async Task An_individual_permission_counts_at_every_position_of_the_account()
    {
        var head = _world.AddRole("head", Permissions.Documents.View, Permissions.Documents.ViewUnit);
        var hr = _world.AddPerson("hr.head@example.com", (_world.AHr, _world.Hr, true), (_world.SDev, head, false));
        foreach (var person in new[] { _world.EmployeeA, _world.EmployeeS })
        {
            var member = _world.Db.Members.Include(static m => m.PermissionOverrides).Single(m => m.Id == person.Id);
            member.SetPermissionOverrides([Permissions.Documents.ViewUnit], []);
        }

        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var users = _world.As(hr);

        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new SetUserStatusCommand(_world.EmployeeA.Id, false))).Failure());
        Assert.True((await users.SendAsync(new SetUserStatusCommand(_world.EmployeeS.Id, false))).IsSuccess);
    }

    [Fact]
    public async Task The_administrator_of_a_nested_organization_changes_only_the_positions_there()
    {
        // Review R2-C01: the scope of the permission covers the nested S alone; the person also works in the upper A.
        var hr = _world.AddPerson("hr.s@example.com", (_world.SDev, _world.Hr, true));
        var both = _world.AddPerson("both@example.com", (_world.AHr, _world.Employee, true), (_world.SDev, _world.Employee, false));
        var users = _world.As(hr);
        var positions = new[] { new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true), new PositionInputDto(_world.SDev.Id, _world.Employee.Id, "Інспектор", false) };

        var card = (await users.SendAsync(new GetUserQuery(both.Id))).Ok();
        Assert.False(card.CanEditAccount || card.CanManageSecurity);
        Assert.True(card.CanEditPositions);
        Assert.Null(card.TaxNumber);
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new SetUserStatusCommand(both.Id, false))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new ResetUserPasswordCommand(both.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new UpdateUserCommand(both.Id, Command(both, positions) with { LastName = "Інше" }))).Failure());
        Assert.True((await users.SendAsync(new UpdateUserCommand(both.Id, Command(both, positions)))).IsSuccess);
        Assert.Contains(_world.PositionsOf(both), p => p.OrganizationUnitId == _world.SDev.Id && p.Title == "Інспектор");
    }

    [Fact]
    public async Task Details_say_what_the_administrator_may_change()
    {
        var users = _world.As(_world.HrA);

        var own = (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        var shared = (await users.SendAsync(new GetUserQuery(_world.Shared.Id))).Ok();

        Assert.True(own.CanEditAccount && own.CanEditPositions && own.CanManageSecurity);
        Assert.False(shared.CanEditAccount);
        Assert.True(shared.CanEditPositions);
        Assert.False(shared.CanManageSecurity);
        Assert.Equal(_world.B.Id, Assert.Single(shared.Positions, static p => !p.IsManaged).Organization.Id);
    }

    [Fact]
    public async Task The_card_keeps_the_taxpayer_number_of_ten_digits()
    {
        var users = _world.As(_world.HrA);
        var position = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);

        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = " 1234567899 " }))).IsSuccess);
        Assert.Equal("1234567899", (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok().TaxNumber);

        var malformed = await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = "12345" }));
        Assert.Equal(ErrorType.Validation, malformed.Failure());
        var wrongCheckDigit = await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = "1234567890" }));
        Assert.Equal(ErrorType.Validation, wrongCheckDigit.Failure());
        Assert.Equal("1234567899", (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok().TaxNumber);

        // Only the administrator of the whole account changes it on an account shared with another organization.
        var shared = await users.SendAsync(new UpdateUserCommand(_world.Shared.Id, Command(_world.Shared, position, new PositionInputDto(_world.BProj.Id, _world.Employee.Id, null, false)) with { TaxNumber = "1234567899" }));
        Assert.Equal(ErrorType.Forbidden, shared.Failure());
    }

    [Fact]
    public async Task A_taxpayer_number_belongs_to_one_account_and_its_absence_shows_on_the_card()
    {
        var users = _world.As(_world.HrA);
        var position = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);
        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = "1234567899" }))).IsSuccess);

        // A certificate carries one number, so it may name only one account: neither a new account nor another one takes it.
        var created = await users.SendAsync(new CreateUserCommand(NewUser("twin@example.com", position) with { TaxNumber = "1234567899" }));
        Assert.Equal("tax_number_taken", created.Error?.Code);
        Assert.False(_world.Master.Users.Any(u => u.Email == "twin@example.com"));
        var other = await _world.As(_world.Admin).SendAsync(new UpdateUserCommand(_world.HrA.Id, Command(_world.HrA, new PositionInputDto(_world.AHr.Id, _world.Hr.Id, null, true), new PositionInputDto(_world.BProj.Id, _world.Employee.Id, null, false)) with { TaxNumber = "1234567899" }));
        Assert.Equal("tax_number_taken", other.Error?.Code);

        // Saving the account with its own number again is no conflict.
        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = "1234567899" }))).IsSuccess);

        // Without a number the person cannot sign: the card says so even to whoever does not see the number itself.
        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = string.Empty }))).IsSuccess);
        var details = (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.False(details.HasTaxNumber);
        Assert.Null(details.TaxNumber);
        var shared = (await users.SendAsync(new GetUserQuery(_world.Shared.Id))).Ok();
        Assert.Null(shared.TaxNumber);
        Assert.True(shared.HasTaxNumber);
    }

    [Fact]
    public async Task An_administrator_learns_nothing_of_the_numbers_of_accounts_they_may_not_see()
    {
        // Review R2-Q01: a refusal for a number held elsewhere would tell an organization's administrator whose number it
        // is (an oracle over every organization, trial imports included) and let them occupy it. They are refused only
        // for the accounts they administer; the signature binds a number to one account for good.
        var users = _world.As(_world.HrA);
        var position = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);
        var elsewhere = _world.EmployeeB.TaxNumber!;
        var shared = _world.Shared.TaxNumber!;

        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = elsewhere }))).IsSuccess);
        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = shared }))).IsSuccess);

        // A trial import tells as little: only a number an account of theirs holds (now EmployeeA's) is a conflict.
        _world.SheetRows = [Row(2, "twin.import@example.com", "A-HR") with { TaxNumber = elsewhere }, Row(3, "twin.shared@example.com", "A-HR") with { TaxNumber = shared }];
        Assert.Equal([3], (await users.SendAsync(new ImportUsersCommand(File(), true))).Ok().Errors.Select(static e => e.Row));
        Assert.True((await users.SendAsync(new CreateUserCommand(NewUser("twin.b@example.com", position) with { TaxNumber = elsewhere }))).IsSuccess);

        // Nothing was confirmed, so nobody holds a number for good: the stored numbers stay unconfirmed.
        Assert.DoesNotContain(_world.Master.Users, u => u.TaxNumberConfirmedAt != null);

        // The administrator of every organization sees every account and is still refused, so they resolve a conflict.
        var platform = await _world.As(_world.Admin).SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = _world.HrA.TaxNumber }));
        Assert.Equal("tax_number_taken", platform.Error?.Code);
    }

    [Fact]
    public async Task A_platform_administrator_finds_who_holds_a_number_and_an_organizations_administrator_learns_nothing_new()
    {
        // Review R2-V03: two accounts with one number (an organization's administrator typed it without seeing the
        // other) are resolved by the administrator of every organization, who sees both, finds them by the number and
        // reads whose owner proved it; an organization's administrator learns nothing of the other account.
        var position = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);
        var twin = _world.EmployeeB.TaxNumber!;
        Assert.True((await _world.As(_world.HrA).SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = twin }))).IsSuccess);

        // Both organizations share one database here, so the save above recorded every person it read with a position
        // in it as a member of A, EmployeeB too (in production B's people have no positions in A's database). EmployeeB's
        // membership of B, older than that one, is the earliest: the card names the organization it opens in.
        _world.Master.Memberships.Add(new Membership(_world.EmployeeB.Id, _world.B.Id, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var owner = _world.Master.Users.Single(u => u.Id == _world.EmployeeB.Id);
        var bound = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        _world.Master.Entry(owner).Property(static u => u.TaxNumberConfirmedAt).CurrentValue = bound;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var platform = _world.As(_world.Admin);

        var card = (await platform.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.False(card.TaxNumberConfirmed);
        Assert.Null(card.TaxNumberConfirmedAt);
        Assert.True(card.CanReadTaxNumberEvidence);
        var holder = Assert.Single(card.TaxNumberHolders!);
        Assert.Equal(_world.EmployeeB.Id, holder.Id);
        Assert.Equal(_world.EmployeeB.Email, holder.Email);
        Assert.Equal(bound, holder.ConfirmedAt);
        Assert.Equal("B", holder.OrganizationCode);
        var owners = (await platform.SendAsync(new GetUserQuery(_world.EmployeeB.Id))).Ok();
        Assert.True(owners.TaxNumberConfirmed);
        Assert.Equal(bound, owners.TaxNumberConfirmedAt);

        // The list of A here holds everyone with a position in the shared database, so both holders are found, and only
        // they (in production the list of B's organization finds EmployeeB).
        var found = (await platform.SendAsync(new ListUsersQuery(new UserFilterDto { PageSize = 100 }, $" {twin} "))).Ok();
        Assert.Equal(new[] { _world.EmployeeA.Id, _world.EmployeeB.Id }.Order(), found.Items.Select(static u => u.Id).Order());
        Assert.Equal(ErrorType.Validation, (await platform.SendAsync(new ListUsersQuery(new UserFilterDto(), "1234567890"))).Failure());
        Assert.Equal(ErrorType.Validation, (await platform.SendAsync(new ListUsersQuery(new UserFilterDto(), " "))).Failure());

        // A change to a number another account holds names that account for them.
        var refused = await platform.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = _world.HrA.TaxNumber }));
        Assert.Equal("tax_number_taken", refused.Error?.Code);
        Assert.Contains(_world.HrA.Email!, refused.Error!.Message, StringComparison.Ordinal);

        // The organization's administrator sees whether the number is bound to the account they manage, nothing of the
        // others, may not search by a number and is told no holder's name.
        var hr = _world.As(_world.HrA);
        var theirs = (await hr.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.False(theirs.TaxNumberConfirmed);
        Assert.Null(theirs.TaxNumberHolders);
        Assert.False(theirs.CanReadTaxNumberEvidence);
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new ListUsersQuery(new UserFilterDto(), twin))).Failure());
        var theirsRefused = await hr.SendAsync(new CreateUserCommand(NewUser("twin.hr@example.com", position) with { TaxNumber = twin }));
        Assert.Equal("tax_number_taken", theirsRefused.Error?.Code);
        Assert.DoesNotContain(_world.EmployeeA.Email!, theirsRefused.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_number_is_checked_only_when_it_changes()
    {
        // Review R2-V03: an organization's administrator entered a number another account holds (they could not see
        // it); the administrator of every organization, who sees both, still edits that account's name and positions with
        // the number it has — only a change to a number someone else holds is refused.
        var position = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);
        var twin = _world.EmployeeB.TaxNumber!;
        Assert.True((await _world.As(_world.HrA).SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = twin }))).IsSuccess);
        var platform = _world.As(_world.Admin);

        var renamed = await platform.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { LastName = "Перейменована", TaxNumber = $" {twin} " }));
        Assert.True(renamed.IsSuccess, renamed.Error?.Message);
        Assert.Equal("Перейменована", _world.Master.Users.AsNoTracking().Single(u => u.Id == _world.EmployeeA.Id).LastName);

        var changed = await platform.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = _world.HrA.TaxNumber }));
        Assert.Equal("tax_number_taken", changed.Error?.Code);
        Assert.Equal(twin, _world.Master.Users.AsNoTracking().Single(u => u.Id == _world.EmployeeA.Id).TaxNumber);
    }

    [Fact]
    public async Task Saving_the_positions_of_a_shared_account_tells_nothing_of_its_hidden_number()
    {
        // Review R2-V02: the card of an account shared with another organization hides its number, but the positions
        // were saved with the number guessed right and refused with any other, so PUT /users/{id} told whose number it is.
        var users = _world.As(_world.HrA);
        var positions = new[] { new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, false), new PositionInputDto(_world.BProj.Id, _world.Employee.Id, null, true) };
        var right = _world.Shared.TaxNumber!;
        var wrong = TestTaxNumbers.Next();

        var guessedRight = await users.SendAsync(new UpdateUserCommand(_world.Shared.Id, Command(_world.Shared, positions) with { TaxNumber = right }));
        var guessedWrong = await users.SendAsync(new UpdateUserCommand(_world.Shared.Id, Command(_world.Shared, positions) with { TaxNumber = wrong }));

        Assert.Equal(ErrorType.Forbidden, guessedRight.Failure());
        Assert.Equal(Describe(guessedWrong.Error), Describe(guessedRight.Error));

        // Without a number (the card sends none it does not show) the positions are saved as before.
        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.Shared.Id, Command(_world.Shared, positions)))).IsSuccess);
        Assert.Equal(right, _world.Master.Users.AsNoTracking().Single(u => u.Id == _world.Shared.Id).TaxNumber);

        static string Describe(Error? error) => $"{error?.Type} {error?.Code} {error?.Message}";
    }

    [Fact]
    public async Task A_trial_import_answers_alike_whether_or_not_a_hidden_account_holds_the_number()
    {
        // Review R2-W01: a row repeating the number its account holds skipped the check, also for an account whose number
        // the importer may not see — so the report differed by whether a guess of that account's number was right.
        var users = _world.As(_world.HrA);
        var position = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);
        var guess = TestTaxNumbers.Next();
        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = guess }))).IsSuccess);
        _world.SheetRows = [Row(2, _world.Shared.Email!, "A-HR") with { TaxNumber = guess }, Row(3, _world.EmployeeB.Email!, "A-HR") with { TaxNumber = guess }];

        var reports = new List<UserImportReportDto>();
        foreach (var held in new[] { guess, TestTaxNumbers.Next() })
        {
            foreach (var hidden in new[] { _world.Shared, _world.EmployeeB })
            {
                var stored = _world.Master.Users.Single(u => u.Id == hidden.Id);
                stored.SetTaxNumber(held);
            }

            _world.Master.SaveChanges();
            foreach (var dryRun in new[] { true, false })
            {
                reports.Add((await users.SendAsync(new ImportUsersCommand(File(), dryRun))).Ok());
            }
        }

        // Byte for byte: the hidden accounts' numbers decide nothing, in the trial run and the import alike.
        var json = reports.Select(static r => System.Text.Json.JsonSerializer.Serialize(r)).ToList();
        Assert.Equal(json[0], json[2]);
        Assert.Equal(json[1], json[3]);
        Assert.False(reports[1].Applied);
        Assert.Equal([2, 2, 3, 3], reports[0].Errors.Select(static e => e.Row));
        Assert.Contains(reports[0].Errors, static e => e.Row == 2 && e.Message == UserDirectory.TaxNumberTakenMessage);
    }

    [Fact]
    public void Imports_and_their_checks_are_limited_per_person()
    {
        // Review R2-Q01: a trial import is no free lookup either.
        var options = new UserRateLimitOptions();
        Assert.Equal(20, options.UserImports);
        var person = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", _world.HrA.Id.ToString())], "Jwt")),
        };
        var anonymous = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        Assert.Equal($"user-imports:{_world.HrA.Id}", PersonRateLimits.Within(person, UserRateLimitPolicies.UserImports, options.UserImports, TimeSpan.FromHours(1)).PartitionKey);
        Assert.StartsWith("user-imports:", PersonRateLimits.Within(anonymous, UserRateLimitPolicies.UserImports, options.UserImports, TimeSpan.FromHours(1)).PartitionKey, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Details_offer_the_whole_account_only_where_the_commands_allow_it()
    {
        var users = _world.As(_world.HrA);
        var position = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);
        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { TaxNumber = "1234567899" }))).IsSuccess);
        Assert.Equal("1234567899", (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok().TaxNumber);

        // Review R2-N05: the account also works in an organization whose positions this database does not hold; only a
        // platform administrator changes it as a whole, and the card no longer offers it.
        _world.WorksElsewhere(_world.EmployeeA, _world.B.Id);
        var details = (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.False(details.CanEditAccount);
        Assert.False(details.CanManageSecurity);
        Assert.True(details.CanEditPositions);
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new ResetUserPasswordCommand(_world.EmployeeA.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position) with { LastName = "Інше" }))).Failure());

        // Review R2-T04: the taxpayer number is shown only to whoever may change the account as a whole, and the
        // positions are saved without it, keeping the stored number.
        Assert.Null(details.TaxNumber);
        Assert.True((await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, position with { Title = "Інспектор" })))).IsSuccess);
        var platform = (await _world.As(_world.Admin).SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.True(platform.CanEditAccount && platform.CanManageSecurity);
        Assert.Equal("1234567899", platform.TaxNumber);
    }

    [Fact]
    public async Task Details_show_the_sign_in_locks_and_the_activation_pause()
    {
        // Review R1-T05: an administrator sees why the owner cannot sign in or get a code.
        var users = _world.As(_world.HrA);
        var empty = (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.Null(empty.LockedOutUntil);
        Assert.Null(empty.NewDevicesLockedUntil);
        Assert.Null(empty.ActivationPausedUntil);
        Assert.False(empty.LongActivationCodes);

        // Whole microseconds: what PostgreSQL keeps.
        var now = DateTimeOffset.UtcNow;
        now = now.AddTicks(-(now.Ticks % 10));
        for (var i = 0; i < 15; i++)
        {
            _world.EmployeeA.RecordActivationFailure(now, 15, 60, TimeSpan.FromMinutes(15), TimeSpan.FromDays(1));
        }

        _world.EmployeeA.LockoutEnd = now.AddMinutes(10);
        _world.Master.SaveChanges();
        var guards = users.Get<SignInGuardStore>();
        var address = SignInGuardStore.AddressKey(_world.EmployeeA.NormalizedEmail);
        Assert.True((await guards.ReserveAsync(address, new SignInGuardLimits(1, TimeSpan.FromHours(1), TimeSpan.FromMinutes(15)), TestContext.Current.CancellationToken)).Locks);

        var paused = (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.Equal(_world.EmployeeA.ActivationPausedUntil, paused.ActivationPausedUntil);
        Assert.Equal(_world.EmployeeA.LockoutEnd, paused.LockedOutUntil);
        Assert.True(paused.IsLockedOut);
        Assert.NotNull(paused.NewDevicesLockedUntil);
        Assert.False(paused.LongActivationCodes);

        // The ceiling: no pause to wait out, long codes from now on.
        for (var i = 0; i < 45; i++)
        {
            _world.EmployeeA.RecordActivationFailure(now, 15, 60, TimeSpan.FromMinutes(15), TimeSpan.FromDays(1));
        }

        _world.Master.SaveChanges();
        var blocked = (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.True(blocked.LongActivationCodes);
        Assert.Null(blocked.ActivationPausedUntil);
    }

    [Fact]
    public async Task Details_follow_what_the_account_holds_in_every_organization()
    {
        // Review R2-N05: the account manages roles in another organization, a permission the HR officer here lacks.
        var users = _world.As(_world.HrA, services => services.AddSingleton<IAccountPermissions>(p => new HoldingElsewhere(p.GetRequiredService<IPermissionResolver>(), _world.EmployeeA.Id, Permissions.Roles.Manage, Unavailable: false)));
        var details = (await users.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();

        Assert.False(details.CanEditAccount || details.CanEditPositions || details.CanManageSecurity);
        Assert.Null(details.TaxNumber);
        Assert.Equal(ErrorType.Forbidden, (await users.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Command(_world.EmployeeA, new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true))))).Failure());

        // An organization of the account that does not answer: the card still opens and offers no change the server
        // would refuse.
        var unavailable = _world.As(_world.HrA, services => services.AddSingleton<IAccountPermissions>(p => new HoldingElsewhere(p.GetRequiredService<IPermissionResolver>(), _world.EmployeeA.Id, Permissions.Roles.Manage, Unavailable: true)));
        var card = (await unavailable.SendAsync(new GetUserQuery(_world.EmployeeA.Id))).Ok();
        Assert.False(card.CanEditAccount || card.CanEditPositions || card.CanManageSecurity);
        Assert.Equal(_world.EmployeeA.Email, card.Email);
    }

    [Fact]
    public async Task Shared_accounts_keep_their_foreign_positions_and_personal_data()
    {
        var users = _world.As(_world.HrA);
        var positions = new[]
        {
            new PositionInputDto(_world.AHr.Id, _world.Employee.Id, "Інспектор", false),
            new PositionInputDto(_world.BProj.Id, _world.Employee.Id, null, true),
        };

        var renamed = await users.SendAsync(new UpdateUserCommand(_world.Shared.Id, Command(_world.Shared, positions) with { LastName = "Інше" }));
        var moved = await users.SendAsync(new UpdateUserCommand(_world.Shared.Id, Command(_world.Shared, positions[0])));
        var blocked = await users.SendAsync(new SetUserStatusCommand(_world.Shared.Id, false));

        Assert.Equal(ErrorType.Forbidden, renamed.Failure());
        Assert.True(moved.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, blocked.Failure());
        Assert.Contains(_world.PositionsOf(_world.Shared), p => p.OrganizationUnitId == _world.BProj.Id && p.IsPrimary);
        Assert.Contains(_world.PositionsOf(_world.Shared), p => p.OrganizationUnitId == _world.AHr.Id && p.Title == "Інспектор");
    }

    [Fact]
    public async Task Positions_outside_own_organizations_cannot_be_added_to_shared_accounts()
    {
        var result = await _world.As(_world.HrA).SendAsync(new UpdateUserCommand(
            _world.EmployeeA.Id,
            Command(_world.EmployeeA, new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true), new PositionInputDto(_world.BProj.Id, _world.Employee.Id, null, false))));

        Assert.Equal(ErrorType.Forbidden, result.Failure());
    }

    [Fact]
    public async Task Import_rejects_units_and_accounts_of_other_organizations()
    {
        _world.SheetRows =
        [
            Row(2, "new.a@example.com", "A-HR"),
            Row(3, "new.b@example.com", "B-PROJ"),
            Row(4, _world.EmployeeB.Email!, "A-HR"),
            Row(5, _world.Shared.Email!, "A-HR"),
            Row(6, "new.none@example.com", null),
        ];

        var report = (await _world.As(_world.HrA).SendAsync(new ImportUsersCommand(File(), true))).Ok();

        Assert.Equal([3, 4, 5, 6], report.Errors.Select(static e => e.Row).Order());
    }

    [Fact]
    public async Task Import_counts_what_an_account_holds_in_every_organization()
    {
        // Review R2-N03: a platform administrator individually denied the handling of requests imports an account that
        // handles requests in another organization.
        _world.WorksElsewhere(_world.EmployeeA, _world.B.Id);
        _world.SheetRows = [Row(2, _world.EmployeeA.Email!, "S-DEV")];
        string[] powers = [Permissions.Administration.AllOrganizations, Permissions.Users.View, Permissions.Users.Manage, Permissions.Users.Import, Permissions.Documents.View, Permissions.Chats.Use];

        var plain = (await _world.As(_world.Admin, powers).SendAsync(new ImportUsersCommand(File(), true))).Ok();
        var wider = (await _world.As(_world.Admin, powers, services => services.AddSingleton<IAccountPermissions>(p => new HoldingElsewhere(p.GetRequiredService<IPermissionResolver>(), _world.EmployeeA.Id, Permissions.Tickets.Manage, Unavailable: false))).SendAsync(new ImportUsersCommand(File(), true))).Ok();

        Assert.Empty(plain.Errors);
        Assert.Equal("Цей обліковий запис має більше прав, ніж Ви, тому імпорт не може його змінювати.", Assert.Single(wider.Errors).Message);
    }

    [Fact]
    public async Task Import_applies_rows_of_own_organizations()
    {
        _world.SheetRows = [Row(2, "new.a@example.com", "A-HR"), Row(3, _world.EmployeeA.Email!, "S-DEV")];

        var report = (await _world.As(_world.HrA).SendAsync(new ImportUsersCommand(File(), false))).Ok();

        Assert.True(report.Applied);
        Assert.Equal((1, 1), (report.UsersToCreate, report.UsersToUpdate));
        Assert.Equal(_world.SDev.Id, Assert.Single(_world.PositionsOf(_world.EmployeeA)).OrganizationUnitId);
    }

    [Fact]
    public async Task Structure_managers_change_only_their_organizations()
    {
        var organization = _world.As(_world.StewardA);

        var topLevel = await organization.SendAsync(new CreateUnitCommand(Unit("NEW-ORG", _world.OrganizationType.Id, null)));
        var inForeign = await organization.SendAsync(new CreateUnitCommand(Unit("NEW-B", _world.DivisionType.Id, _world.B.Id)));
        var inOwn = await organization.SendAsync(new CreateUnitCommand(Unit("NEW-A", _world.DivisionType.Id, _world.A.Id)));
        var editForeign = await organization.SendAsync(new UpdateUnitCommand(_world.BProj.Id, Unit("B-PROJ", _world.DivisionType.Id, _world.B.Id)));
        var moveOut = await organization.SendAsync(new UpdateUnitCommand(_world.AHr.Id, Unit("A-HR", _world.DivisionType.Id, _world.B.Id)));
        var demote = await organization.SendAsync(new UpdateUnitCommand(_world.S.Id, Unit("S", _world.DivisionType.Id, _world.A.Id)));
        var rename = await organization.SendAsync(new UpdateUnitCommand(_world.A.Id, Unit("A", _world.OrganizationType.Id, null) with { Name = "Нова назва" }));

        Assert.Equal(ErrorType.Forbidden, topLevel.Failure());
        Assert.Equal(ErrorType.Forbidden, inForeign.Failure());
        Assert.True(inOwn.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, editForeign.Failure());
        Assert.Equal(ErrorType.Forbidden, moveOut.Failure());
        Assert.Equal(ErrorType.Forbidden, demote.Failure());
        Assert.True(rename.IsSuccess);
    }

    [Fact]
    public async Task Cabinet_wide_administrators_create_top_level_organizations()
    {
        var result = await _world.As(_world.Admin).SendAsync(new CreateUnitCommand(Unit("NEW-ORG", _world.OrganizationType.Id, null)));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Structure_grid_and_options_are_limited_to_own_organizations()
    {
        var organization = _world.As(_world.StewardA);

        var list = await organization.SendAsync(new ListUnitsQuery { PageSize = 100 });
        var options = await organization.SendAsync(new ListUnitOptionsQuery(Permissions.Structure.Manage));
        var details = await organization.SendAsync(new GetUnitQuery(_world.BProj.Id));

        Assert.DoesNotContain(list.Ok().Items, u => u.Id == _world.B.Id || u.Id == _world.BProj.Id);
        Assert.Equal([_world.A.Id], options.Where(static o => o.Depth == 0).Select(static o => o.Id));
        Assert.False(details.Ok().CanManage);
    }

    [Fact]
    public void Only_the_system_administrator_role_administers_every_organization()
    {
        Assert.All(
            SystemRoles.All.Where(static r => r.Code != SystemRoles.Administrator),
            static r => Assert.DoesNotContain(Permissions.Administration.AllOrganizations, r.Permissions));
    }

    /// <summary>
    /// Builds an update command that keeps the account's personal data.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="positions">The positions.</param>
    /// <returns>The command.</returns>
    private static UserFormDto Command(User user, params PositionInputDto[] positions)
        => new(user.Email!, user.LastName, user.FirstName, user.MiddleName, user.PhoneNumber, positions, [], []);

    /// <summary>
    /// Builds a creation command.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <param name="positions">The positions.</param>
    /// <returns>The command.</returns>
    private static UserFormDto NewUser(string email, params PositionInputDto[] positions)
        => new(email, "Новий", "Користувач", null, null, positions, [], []);

    /// <summary>
    /// Builds a unit command.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="typeId">The type.</param>
    /// <param name="parentId">The parent.</param>
    /// <returns>The command.</returns>
    private static UnitFormDto Unit(string code, Guid typeId, Guid? parentId)
        => new(code, $"Підрозділ {code}", null, typeId, parentId, 0, IsActive: true);

    /// <summary>
    /// Builds an import file; its content is supplied by the fake spreadsheet.
    /// </summary>
    /// <returns>The file.</returns>
    private static FileUpload File() => new(Stream.Null, "users.xlsx", "application/octet-stream", 1);

    /// <summary>
    /// Builds an import row.
    /// </summary>
    /// <param name="row">The row number.</param>
    /// <param name="email">The e-mail.</param>
    /// <param name="unitCode">The unit code, or <see langword="null"/> for no position.</param>
    /// <returns>The row.</returns>
    private UserSheetRow Row(int row, string email, string? unitCode)
        => new(row, email, "Імпорт", "Тест", null, null, unitCode, unitCode is null ? null : _world.Employee.Code, null, null);

    /// <summary>
    /// The permissions of accounts across organizations, where one account holds a permission in another organization
    /// (whose positions this database does not hold), or where that organization does not answer.
    /// </summary>
    /// <param name="Resolver">The permissions here.</param>
    /// <param name="Account">The account that holds more elsewhere.</param>
    /// <param name="Permission">What it holds elsewhere.</param>
    /// <param name="Unavailable">Whether its other organization does not answer a decision that needs every organization.</param>
    private sealed record HoldingElsewhere(IPermissionResolver Resolver, Guid Account, string Permission, bool Unavailable) : IAccountPermissions
    {
        /// <inheritdoc />
        public async Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken)
        {
            var permissions = new HashSet<string>(await Resolver.GetEffectivePermissionsAsync(userId, cancellationToken), StringComparer.Ordinal);
            if (userId == Account)
            {
                permissions.Add(Permission);
            }

            return permissions;
        }

        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetCompleteUnionAsync(Guid userId, CancellationToken cancellationToken)
            => Unavailable && userId == Account ? throw new OrganizationUnavailableException() : GetUnionAsync(userId, cancellationToken);
    }
}
