using ODC.Modules.People.Structure.Units.Queries.GetUnit;
using ODC.Modules.People.Structure.Units.Queries.GetUnitTree;
using ODC.Modules.People.Structure.Units.Queries.ListUnitStaff;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Structure;

/// <summary>
/// The structure page: the tree of units (inactive ones only on request, staff counts) and the staff of a unit (active
/// people only, leaders first, search and pages).
/// </summary>
public sealed class UnitTreeTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitTreeTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public UnitTreeTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_tree_nests_the_units_under_their_parents_with_their_staff_counts()
    {
        var tree = (await _world.As(_world.StewardA).SendAsync(new GetUnitTreeQuery(false))).Ok();

        Assert.Equal(["A", "B"], tree.Select(static n => n.Code));
        var a = tree[0];
        Assert.Equal(["A-HR", "S"], a.Children.Select(static n => n.Code));
        Assert.Equal("S-DEV", Assert.Single(a.Children[1].Children).Code);
        Assert.Equal(1, a.StaffCount);
        Assert.Equal(4, a.Children[0].StaffCount);
        Assert.True(a.Type.IsOrganization);
        Assert.False(a.Children[0].Type.IsOrganization);
    }

    [Fact]
    public async Task Inactive_units_and_their_branches_are_shown_only_on_request()
    {
        _world.S.SetActive(false);
        _world.Db.SaveChanges();
        var steward = _world.As(_world.StewardA);

        var active = (await steward.SendAsync(new GetUnitTreeQuery(false))).Ok();
        var all = (await steward.SendAsync(new GetUnitTreeQuery(true))).Ok();

        Assert.Equal(["A-HR"], active[0].Children.Select(static n => n.Code));
        var s = Assert.Single(all[0].Children, static n => n.Code == "S");
        Assert.False(s.IsActive);
        Assert.Single(s.Children);
    }

    [Fact]
    public async Task The_page_of_a_unit_lists_inactive_units_inside_only_to_who_manages_the_structure()
    {
        _world.S.SetActive(false);
        _world.Db.Members.Single(m => m.Id == _world.EmployeeA.Id).SetPermissionOverrides([Permissions.Structure.View], []);
        _world.Db.SaveChanges();

        var seen = (await _world.As(_world.EmployeeA).SendAsync(new GetUnitQuery(_world.A.Id))).Ok();
        var managed = (await _world.As(_world.StewardA).SendAsync(new GetUnitQuery(_world.A.Id))).Ok();

        Assert.Equal(["A-HR"], seen.Children.Select(static n => n.Code));
        Assert.Equal(["A-HR", "S"], managed.Children.Select(static n => n.Code));
    }

    [Fact]
    public async Task Units_are_ordered_by_their_sort_order_before_their_names()
    {
        _world.B.Update("B", "Підрозділ B", null, _world.OrganizationType.Id, -1);
        _world.Db.SaveChanges();

        var tree = (await _world.As(_world.StewardA).SendAsync(new GetUnitTreeQuery(false))).Ok();

        Assert.Equal(["B", "A"], tree.Select(static n => n.Code));
    }

    [Fact]
    public async Task Only_people_who_see_the_structure_get_the_tree_or_the_staff()
    {
        var employee = _world.As(_world.EmployeeA);

        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new GetUnitTreeQuery(false))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new ListUnitStaffQuery(_world.AHr.Id, new PageRequest()))).Failure());
    }

    [Fact]
    public async Task The_staff_of_a_unit_lists_its_leaders_first_then_by_name()
    {
        _world.Hr.Update(_world.Hr.Name, null, isLeadership: true);
        _world.Master.SaveChanges();

        var staff = (await _world.As(_world.StewardA).SendAsync(new ListUnitStaffQuery(_world.AHr.Id, new PageRequest()))).Ok();

        Assert.Equal(4, staff.TotalCount);
        Assert.Equal(_world.HrA.Id, staff.Items[0].UserId);
        Assert.True(staff.Items[0].IsLeadership);
        Assert.Equal([_world.EmployeeA.Id, _world.Shared.Id, _world.StewardA.Id], staff.Items.Skip(1).Select(static s => s.UserId));
        Assert.Equal(_world.EmployeeA.Email, staff.Items[1].Email);
        Assert.False(staff.Items.Single(s => s.UserId == _world.Shared.Id).IsPrimary);
    }

    [Fact]
    public async Task The_staff_is_sorted_by_every_shown_column_either_way()
    {
        _world.StewardA.UpdatePersonalData("Тест", "steward.a", null, "+380440000001");
        _world.HrA.UpdatePersonalData("Тест", "hr.a", null, "+380440000002");
        _world.Master.SaveChanges();
        var (employee, hr, shared, steward) = (_world.EmployeeA.Id, _world.HrA.Id, _world.Shared.Id, _world.StewardA.Id);

        Assert.Equal([employee, hr, shared, steward], await SortedAsync("name", descending: false));
        Assert.Equal([steward, shared, hr, employee], await SortedAsync("name", descending: true));

        // The role's name where there is no official title; equal ones by name.
        Assert.Equal([employee, shared, hr, steward], await SortedAsync("position", descending: false));
        Assert.Equal([steward, hr, employee, shared], await SortedAsync("position", descending: true));
        Assert.Equal([employee, hr, shared, steward], await SortedAsync("email", descending: false));
        Assert.Equal([steward, shared, hr, employee], await SortedAsync("email", descending: true));

        // Whoever has no phone comes last either way.
        Assert.Equal([steward, hr, employee, shared], await SortedAsync("phone", descending: false));
        Assert.Equal([hr, steward, employee, shared], await SortedAsync("phone", descending: true));
    }

    [Fact]
    public async Task Blocked_people_are_not_listed_in_the_staff()
    {
        _world.EmployeeA.SetActive(false);
        _world.Master.SaveChanges();

        var staff = (await _world.As(_world.StewardA).SendAsync(new ListUnitStaffQuery(_world.AHr.Id, new PageRequest()))).Ok();

        Assert.DoesNotContain(staff.Items, s => s.UserId == _world.EmployeeA.Id);
        Assert.Equal(3, staff.TotalCount);
    }

    [Fact]
    public async Task The_staff_is_searched_by_name_and_paged()
    {
        var steward = _world.As(_world.StewardA);

        var found = (await steward.SendAsync(new ListUnitStaffQuery(_world.AHr.Id, new PageRequest { Search = " steward " }))).Ok();
        var page = (await steward.SendAsync(new ListUnitStaffQuery(_world.AHr.Id, new PageRequest { Page = 2, PageSize = 3 }))).Ok();

        Assert.Equal(_world.StewardA.Id, Assert.Single(found.Items).UserId);
        Assert.Equal(4, page.TotalCount);
        Assert.Single(page.Items);
        Assert.Equal(2, page.TotalPages);
    }

    [Theory]
    [InlineData("Тест steward.a")]
    [InlineData("steward  тест")]
    public async Task The_staff_is_searched_by_the_last_and_the_first_name_together(string term)
    {
        var steward = _world.As(_world.StewardA);

        var found = (await steward.SendAsync(new ListUnitStaffQuery(_world.AHr.Id, new PageRequest { Search = term }))).Ok();
        var nobody = (await steward.SendAsync(new ListUnitStaffQuery(_world.AHr.Id, new PageRequest { Search = "Тест невідомий" }))).Ok();

        Assert.Equal(_world.StewardA.Id, Assert.Single(found.Items).UserId);
        Assert.Empty(nobody.Items);
    }

    [Fact]
    public async Task The_staff_of_an_unknown_unit_is_not_found()
    {
        // A unit of another organization is not in this database either: the same answer.
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.StewardA).SendAsync(new ListUnitStaffQuery(Guid.NewGuid(), new PageRequest()))).Failure());
    }

    /// <summary>
    /// Reads the staff of the unit A-HR in an order.
    /// </summary>
    /// <param name="sortBy">The sort key.</param>
    /// <param name="descending">Whether the order is descending.</param>
    /// <returns>The people in the order of the list.</returns>
    private async Task<List<Guid>> SortedAsync(string sortBy, bool descending)
        => [.. (await _world.As(_world.StewardA).SendAsync(new ListUnitStaffQuery(_world.AHr.Id, new PageRequest { SortBy = sortBy, Descending = descending }))).Ok().Items.Select(static s => s.UserId)];
}
