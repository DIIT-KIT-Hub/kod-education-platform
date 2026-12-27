using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.ScheduleMaintenance;

/// <summary>
/// Plans a maintenance on behalf of the administrator: the platform saves, audits and announces it.
/// </summary>
/// <param name="administration">What changes the maintenance, the operator's command alike.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ScheduleMaintenanceHandler(MaintenanceAdministration administration, ICurrentUser currentUser) : IRequestHandler<ScheduleMaintenanceCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(ScheduleMaintenanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Without an account the platform would take the change for the operator's.
        return currentUser.Id is { } administrator
            ? await administration.ScheduleAsync(request.Plan, administrator, cancellationToken)
            : Error.Unauthorized();
    }
}
