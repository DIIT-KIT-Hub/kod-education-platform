using ODC.Platform.Infrastructure.Maintenance;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Maintenance.Commands.ChangeMaintenance;

/// <summary>
/// Changes a planned or running maintenance.
/// </summary>
/// <param name="Id">The window.</param>
/// <param name="Plan">The window as it is to be.</param>
/// <param name="Revision">The revision the change was made from.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record ChangeMaintenanceCommand(Guid Id, MaintenancePlan Plan, int Revision) : ICommand<Result>;
