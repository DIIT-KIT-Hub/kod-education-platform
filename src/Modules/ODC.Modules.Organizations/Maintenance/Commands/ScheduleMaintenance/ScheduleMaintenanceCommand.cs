using ODC.Platform.Infrastructure.Maintenance;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Maintenance.Commands.ScheduleMaintenance;

/// <summary>
/// Plans a maintenance of the cabinet, or begins one now.
/// </summary>
/// <param name="Plan">What it closes and when.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record ScheduleMaintenanceCommand(MaintenancePlan Plan) : ICommand<Result<Guid>>;
