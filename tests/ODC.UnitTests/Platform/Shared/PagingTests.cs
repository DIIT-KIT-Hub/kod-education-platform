using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// Paging of lists: the request is clamped, a far page of a merged list is refused, equal sort keys keep one order and
/// a page reports its window.
/// </summary>
/// <param name="database">The test databases of the class (the order is checked as PostgreSQL sorts).</param>
public sealed class PagingTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [Fact]
    public void Page_request_is_clamped()
    {
        var request = new PageRequest { Page = -5, PageSize = 10_000, Search = "   " };

        Assert.Equal(1, request.Page);
        Assert.Equal(PageRequest.MaxPageSize, request.PageSize);
        Assert.Null(request.Search);
        Assert.Equal(PageRequest.MaxPage, new PageRequest { Page = int.MaxValue }.Page);
    }

    [Fact]
    public void Only_a_far_page_of_a_merged_list_is_refused()
    {
        Assert.Null(new PageRequest { Page = 50, PageSize = 100 }.TooFarForMerge(4));
        Assert.Equal("page_too_far", new PageRequest { Page = 51, PageSize = 100 }.TooFarForMerge(1)?.Code);
    }

    [Fact]
    public void The_rows_of_all_the_databases_together_are_bounded_but_the_first_page_is_always_read()
    {
        Assert.Null(new PageRequest { Page = 1, PageSize = 100 }.TooFarForMerge(500));
        Assert.Null(new PageRequest { Page = 4, PageSize = 50 }.TooFarForMerge(100));
        Assert.Equal("page_too_far", new PageRequest { Page = 5, PageSize = 50 }.TooFarForMerge(100)?.Code);
        Assert.Null(new PageRequest { Page = 0, PageSize = 0 }.TooFarForMerge(0));
    }

    [Fact]
    public void Equal_sort_keys_are_ordered_by_the_identifier()
    {
        database.Reset();
        using var world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);

        var ordered = world.Master.Roles.OrderBy(static r => r.IsSystem).ThenById().Select(static r => r.Id).ToList();

        Assert.True(ordered.Count > 2);
        Assert.Equal(world.Master.Roles.AsEnumerable().OrderBy(static r => r.IsSystem).ThenBy(static r => r.Id).Select(static r => r.Id), ordered);
    }

    [Fact]
    public void Paged_result_reports_the_window()
    {
        var page = new PagedResult<int>([21, 22], 2, 20, 22);

        Assert.Equal(2, page.TotalPages);
        Assert.Equal(21, page.FirstItemIndex);
        Assert.Equal(22, page.LastItemIndex);
        Assert.True(page.HasPrevious);
        Assert.False(page.HasNext);
    }
}
