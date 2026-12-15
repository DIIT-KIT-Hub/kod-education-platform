using System.ComponentModel.DataAnnotations;
using ODC.Modules.People.Users.Dtos;

namespace ODC.Modules.People.Users.Queries.ListUsers;

/// <summary>
/// Body of <c>POST /api/v1/users/searches</c>: the taxpayer number with the filters and paging of the user grid.
/// </summary>
/// <param name="TaxNumber">The exact taxpayer number (РНОКПП, ten digits) the accounts hold, confirmed or not.</param>
/// <param name="Page">The 1-based page number.</param>
/// <param name="PageSize">The page size.</param>
/// <param name="Search">The free-text search term.</param>
/// <param name="SortBy">The sort key (unknown keys fall back to the default order).</param>
/// <param name="Descending">Whether sorting is descending.</param>
/// <param name="Status">The account state filter.</param>
/// <param name="UnitId">The unit filter; users with a position in the unit or any of its descendants match.</param>
/// <param name="RoleId">The role filter.</param>
public sealed record UserSearchRequestDto(
    [Display(Name = "РНОКПП")][Required][MaxLength(32)] string TaxNumber,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    string? SortBy = null,
    bool? Descending = null,
    UserStatusFilter? Status = null,
    Guid? UnitId = null,
    Guid? RoleId = null)
{
    /// <summary>
    /// The filters and paging without the number, normalized like those of the query string.
    /// </summary>
    /// <returns>The filter.</returns>
    public UserFilterDto ToFilter() => new()
    {
        Page = Page,
        PageSize = PageSize,
        Search = Search,
        SortBy = SortBy,
        Descending = Descending,
        Status = Status,
        UnitId = UnitId,
        RoleId = RoleId,
    };
}
