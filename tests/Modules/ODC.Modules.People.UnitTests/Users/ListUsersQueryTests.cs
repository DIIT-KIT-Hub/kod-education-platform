using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// The list of accounts reads each row's shown position once, however many columns come from it.
/// </summary>
public sealed class ListUsersQueryTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The SQL the organization's context sends.
    /// </summary>
    private readonly SqlRecorder _sql = new();

    /// <summary>
    /// The cabinet with organizations A and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListUsersQueryTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases.</param>
    public ListUsersQueryTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(
            database.MasterOptions,
            new DbContextOptionsBuilder<OrganizationDbContext>(database.OrganizationOptions).AddInterceptors(_sql).Options);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_page_reads_the_positions_once_per_row_and_not_once_per_shown_column()
    {
        _sql.Clear();

        var result = await _world.As(_world.Admin).SendAsync(new ListUsersQuery(new UserFilterDto { PageSize = 100 }));

        Assert.Equal(8, result.Ok().Items.Count);
        var members = _sql.Commands.Where(static c => c.Contains("FROM members", StringComparison.Ordinal)).ToList();
        var count = Assert.Single(members, static c => c.StartsWith("SELECT count", StringComparison.Ordinal));
        var page = Assert.Single(members, static c => c.Contains("LIMIT", StringComparison.Ordinal) && !c.StartsWith("SELECT count", StringComparison.Ordinal));

        // One lateral read of the shown position for the page's rows (not one subquery per column), and none at all in the
        // count of the members.
        Assert.Equal(1, Occurrences(page, "FROM staff_positions"));
        Assert.DoesNotContain("staff_positions", count, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_shown_position_is_the_primary_one_and_a_person_without_one_shows_none()
    {
        var items = (await _world.As(_world.Admin).SendAsync(new ListUsersQuery(new UserFilterDto { PageSize = 100 }))).Ok().Items;

        Assert.Equal(_world.BProj.Name, items.Single(u => u.Id == _world.Shared.Id).Unit);
        Assert.Equal(_world.AHr.Name, items.Single(u => u.Id == _world.EmployeeA.Id).Unit);
    }

    [Fact]
    public async Task The_list_is_sorted_by_the_shown_position_with_whoever_has_none_last_either_way()
    {
        // An official title is what the list shows, so it is what the person is sorted by; equal ones go by name.
        _world.Db.StaffPositions.Single(p => p.UserId == _world.EmployeeS.Id).Update("zavhosp", isPrimary: true);
        _world.Db.SaveChanges();
        var nobody = _world.AddPerson("nobody@example.com");

        var ascending = await ListAsync("position", descending: false);
        var descending = await ListAsync("position", descending: true);

        Guid[] employees = [_world.EmployeeA.Id, _world.EmployeeB.Id, _world.Shared.Id];
        Assert.Equal([.. employees, _world.HelpDeskB.Id, _world.HrA.Id, _world.StewardA.Id, _world.Admin.Id, _world.EmployeeS.Id, nobody.Id], ascending);
        Assert.Equal([_world.EmployeeS.Id, _world.Admin.Id, _world.StewardA.Id, _world.HrA.Id, _world.HelpDeskB.Id, .. employees, nobody.Id], descending);
    }

    [Fact]
    public async Task The_position_sorted_by_is_the_one_inside_the_readers_scope()
    {
        // The administrator of A sees Shared at their position there; the main one, in B, tells nothing by its place.
        _world.Db.StaffPositions.Single(p => p.UserId == _world.Shared.Id && p.OrganizationUnitId == _world.BProj.Id).Update("aaa", isPrimary: true);
        _world.Db.SaveChanges();

        var items = (await _world.As(_world.HrA).SendAsync(new ListUsersQuery(new UserFilterDto { PageSize = 100, SortBy = "position" }))).Ok().Items;

        Assert.Equal("employee", items.Single(u => u.Id == _world.Shared.Id).Position);
        Assert.Equal(_world.EmployeeA.Id, items[0].Id);
    }

    [Fact]
    public async Task The_list_is_sorted_by_the_shown_status_and_then_by_name()
    {
        // Active, awaiting activation (everybody without a password), locked out for a time, blocked.
        _world.StewardA.PasswordHash = "hash";
        _world.Admin.PasswordHash = "hash";
        _world.HrA.PasswordHash = "hash";
        _world.HrA.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
        _world.EmployeeB.SetActive(false);
        _world.Master.SaveChanges();

        var ascending = await ListAsync("status", descending: false);
        var descending = await ListAsync("status", descending: true);

        Guid[] awaiting = [_world.EmployeeA.Id, _world.EmployeeS.Id, _world.HelpDeskB.Id, _world.Shared.Id];
        Assert.Equal([_world.Admin.Id, _world.StewardA.Id, .. awaiting, _world.HrA.Id, _world.EmployeeB.Id], ascending);
        Assert.Equal([_world.EmployeeB.Id, _world.HrA.Id, .. awaiting, _world.Admin.Id, _world.StewardA.Id], descending);
    }

    [Fact]
    public async Task Whoever_never_signed_in_comes_last_by_the_last_sign_in_either_way()
    {
        var now = DateTimeOffset.UtcNow;
        _world.HrA.RecordSignIn(now.AddDays(-2));
        _world.HrA.UpdatePersonalData("Тест", "hr.a", null, "+380441112233");
        _world.Admin.RecordSignIn(now.AddDays(-1));
        _world.Admin.UpdatePersonalData("Тест", "admin", null, "+380441112234");
        _world.Master.SaveChanges();

        Assert.Equal([_world.HrA.Id, _world.Admin.Id], (await ListAsync("lastSignIn", descending: false)).Take(2));
        Assert.Equal([_world.Admin.Id, _world.HrA.Id], (await ListAsync("lastSignIn", descending: true)).Take(2));
    }

    /// <summary>
    /// Counts the occurrences of a text.
    /// </summary>
    /// <param name="text">The text searched.</param>
    /// <param name="part">What to count.</param>
    /// <returns>The number of occurrences.</returns>
    private static int Occurrences(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// Reads the whole list as the administrator of the cabinet.
    /// </summary>
    /// <param name="sortBy">The sort key.</param>
    /// <param name="descending">Whether the order is descending.</param>
    /// <returns>The accounts in the order of the list.</returns>
    private async Task<List<Guid>> ListAsync(string sortBy, bool descending)
        => [.. (await _world.As(_world.Admin).SendAsync(new ListUsersQuery(new UserFilterDto { PageSize = 100, SortBy = sortBy, Descending = descending }))).Ok().Items.Select(static u => u.Id)];
}
