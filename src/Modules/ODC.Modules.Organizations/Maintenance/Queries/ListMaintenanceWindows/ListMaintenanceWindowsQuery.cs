using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Maintenance.Queries.ListMaintenanceWindows;

/// <summary>
/// The maintenances of the cabinet: the open one first, then the newest, unless another order is asked for (<c>planned</c>,
/// <c>mode</c>, <c>ended</c>, <c>outcome</c>, <c>createdBy</c>, <c>endedBy</c>).
/// </summary>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record ListMaintenanceWindowsQuery : PageRequest, IQuery<Result<PagedResult<MaintenanceWindowDto>>>;
