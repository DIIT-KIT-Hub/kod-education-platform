using ODC.Modules.People.Structure.Units.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnits;

/// <summary>
/// Paging and filter parameters of the unit list.
/// </summary>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record ListUnitsQuery : PageRequest, IQuery<Result<PagedResult<UnitListItemDto>>>
{
    /// <summary>
    /// Gets the unit type filter.
    /// </summary>
    public Guid? TypeId { get; init; }

    /// <summary>
    /// Gets the organization filter (the organization and everything below it).
    /// </summary>
    public Guid? OrganizationId { get; init; }
}
