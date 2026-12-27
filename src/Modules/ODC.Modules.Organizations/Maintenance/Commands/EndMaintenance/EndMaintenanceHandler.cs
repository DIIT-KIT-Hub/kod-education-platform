using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.EndMaintenance;

/// <summary>
/// Ends a maintenance on behalf of the administrator.
/// </summary>
/// <param name="administration">What changes the maintenance, the operator's command alike.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class EndMaintenanceHandler(MaintenanceAdministration administration, ICurrentUser currentUser) : IRequestHandler<EndMaintenanceCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EndMaintenanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } administrator)
        {
            // Without an account the platform would take the change for the operator's.
            return Error.Unauthorized();
        }

        var ended = await administration.EndAsync(request.Id, administrator, cancellationToken);
        return ended.IsSuccess ? Result.Success() : ended.Error;
    }
}
