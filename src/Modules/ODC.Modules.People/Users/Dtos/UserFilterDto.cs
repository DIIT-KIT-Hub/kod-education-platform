using ODC.SharedKernel.Paging;

namespace ODC.Modules.People.Users.Dtos;

/// <summary>
/// Paging and filter parameters of the user grid (also the filters of the export), bound from the query string. The
/// taxpayer number is no part of them: an address is logged by every proxy, so a search by the number is a POST that
/// carries it in its body (review R2-Z01).
/// </summary>
public record UserFilterDto : PageRequest
{
    /// <summary>
    /// Gets the account state filter (all accounts when not given).
    /// </summary>
    public UserStatusFilter? Status { get; init; }

    /// <summary>
    /// Gets the unit filter; users with a position in the unit or any of its descendants match.
    /// </summary>
    public Guid? UnitId { get; init; }

    /// <summary>
    /// Gets the role filter.
    /// </summary>
    public Guid? RoleId { get; init; }
}
