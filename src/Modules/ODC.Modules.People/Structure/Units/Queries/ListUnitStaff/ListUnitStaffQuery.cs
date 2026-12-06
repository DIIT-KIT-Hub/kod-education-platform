using ODC.Modules.People.Structure.Units.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnitStaff;

/// <summary>
/// The request.
/// </summary>
/// <param name="UnitId">The unit.</param>
/// <param name="Paging">The search and paging.</param>
[RequirePermission(Permissions.Structure.View)]
public sealed record ListUnitStaffQuery(Guid UnitId, PageRequest Paging) : IQuery<Result<PagedResult<UnitStaffItemDto>>>;
