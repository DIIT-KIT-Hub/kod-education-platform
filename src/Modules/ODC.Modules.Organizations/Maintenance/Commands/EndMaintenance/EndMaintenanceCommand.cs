using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Maintenance.Commands.EndMaintenance;

/// <summary>
/// Ends a maintenance now, or calls off one that has not begun.
/// </summary>
/// <param name="Id">The window.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record EndMaintenanceCommand(Guid Id) : ICommand<Result>;
