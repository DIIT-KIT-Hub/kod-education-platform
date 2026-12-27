using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.ChangeMaintenance;

/// <summary>
/// Changes a maintenance on behalf of the administrator.
/// </summary>
/// <param name="administration">What changes the maintenance, the operator's command alike.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ChangeMaintenanceHandler(MaintenanceAdministration administration, ICurrentUser currentUser) : IRequestHandler<ChangeMaintenanceCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangeMaintenanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Without an account the platform would take the change for the operator's.
        return currentUser.Id is { } administrator
            ? await administration.ChangeAsync(request.Id, request.Plan, request.Revision, administrator, cancellationToken)
            : Error.Unauthorized();
    }
}
