using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Commands.DeleteSavedRoute;

/// <summary>
/// Deletes the route with its list of people.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="routes">The shared rules of the saved routes.</param>
internal sealed class DeleteSavedRouteHandler(OrganizationDbContext db, SavedRouteService routes) : IRequestHandler<DeleteSavedRouteCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteSavedRouteCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await routes.FindForChangeAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        return await DomainErrors.RunGuardedAsync(() =>
        {
            db.SavedRoutes.Remove(found.Value);
            return routes.SaveAsync(found.Value, AuditActions.SavedRouteDeleted, cancellationToken);
        });
    }
}
