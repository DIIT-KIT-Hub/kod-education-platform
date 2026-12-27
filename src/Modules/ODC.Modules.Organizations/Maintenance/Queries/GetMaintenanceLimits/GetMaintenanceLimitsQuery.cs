using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceLimits;

/// <summary>
/// The limits of a maintenance, for the form that plans one.
/// </summary>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record GetMaintenanceLimitsQuery : IQuery<Result<MaintenanceLimitsDto>>;
