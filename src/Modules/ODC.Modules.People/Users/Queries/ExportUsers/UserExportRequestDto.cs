using System.ComponentModel.DataAnnotations;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// Body of <c>POST /api/v1/user-exports</c>: the file format and the filters of the user grid, by a
/// taxpayer number too.
/// </summary>
/// <param name="Format">The file format.</param>
/// <param name="TaxNumber">The exact taxpayer number (РНОКПП, ten digits) the accounts hold, confirmed or not.</param>
/// <param name="Search">The free-text search term.</param>
/// <param name="Status">The account state filter.</param>
/// <param name="UnitId">The unit filter; users with a position in the unit or any of its descendants match.</param>
/// <param name="RoleId">The role filter.</param>
public sealed record UserExportRequestDto(
    [Display(Name = "Формат файлу")][Required] ReportFormat? Format,
    [Display(Name = "РНОКПП")][MaxLength(32)] string? TaxNumber = null,
    string? Search = null,
    UserStatusFilter? Status = null,
    Guid? UnitId = null,
    Guid? RoleId = null)
{
    /// <summary>
    /// The filters without the number, normalized like those of the query string.
    /// </summary>
    /// <returns>The filter.</returns>
    public UserFilterDto ToFilter() => new()
    {
        Search = Search,
        Status = Status,
        UnitId = UnitId,
        RoleId = RoleId,
    };
}
