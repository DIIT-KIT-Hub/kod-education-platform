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
}
