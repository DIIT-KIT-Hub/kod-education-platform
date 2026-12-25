using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;

/// <summary>
/// Changes the route whole; sharing it and taking it back need the powers over the shared ones.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="routes">The shared rules of the saved routes.</param>
/// <param name="addressing">The steps addressed to positions and groups.</param>
/// <param name="conditions">The conditions of the stages.</param>
internal sealed class UpdateSavedRouteHandler(ICurrentUser currentUser, SavedRouteService routes, RouteAddressing addressing, RouteConditions conditions) : IRequestHandler<UpdateSavedRouteCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateSavedRouteCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await routes.FindForChangeAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        if (request.IsShared && !routes.MayShare)
        {
            return SavedRouteService.CannotShare();
        }

        var route = found.Value;
        return await DomainErrors.RunGuardedAsync(async () =>
        {
            var joins = route.IsShared != request.IsShared;
            route.Rename(request.Name);
            route.Share(request.IsShared, me);
            var stages = await addressing.DescribeAsync(request.Stages, cancellationToken);
            if (!stages.IsSuccess)
            {
                return stages.Error;
            }

            var conditional = await conditions.ReadAsync(stages.Value, route, request.ForTypeId, cancellationToken);
            if (!conditional.IsSuccess)
            {
                return conditional.Error;
            }

            route.WriteFor(request.ForTypeId);
            route.SetStages(conditional.Value);
            route.SetSignature(request.Signature.Format, request.Signature.Packaging, request.Signature.Level, request.Signature.International == true);
            return await routes.CheckAsync(route, joins, cancellationToken) is { } refused
                ? refused
                : await routes.SaveAsync(route, AuditActions.SavedRouteUpdated, cancellationToken);
        });
    }
}
