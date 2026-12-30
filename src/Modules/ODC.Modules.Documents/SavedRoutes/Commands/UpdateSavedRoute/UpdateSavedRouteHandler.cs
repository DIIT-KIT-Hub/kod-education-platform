using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;

/// <summary>
/// Changes the route whole in one transaction, which holds the types of documents the route names; sharing it and taking it back need
/// the powers over the shared ones.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="routes">The shared rules of the saved routes.</param>
/// <param name="addressing">The steps addressed to positions and groups.</param>
/// <param name="conditions">The conditions of the stages.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class UpdateSavedRouteHandler(OrganizationDbContext db, ICurrentUser currentUser, SavedRouteService routes, RouteAddressing addressing, RouteConditions conditions, IAuditLogger audit) : IRequestHandler<UpdateSavedRouteCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateSavedRouteCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        return await DomainErrors.RunGuardedAsync(() => ModelRules.InTransactionAsync<Result>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                var found = await routes.FindForChangeAsync(request.Id, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                if (request.IsShared && !routes.MayShare)
                {
                    return SavedRouteService.CannotShare();
                }

                var route = found.Value;
                if (Revisions.IsStale(request.Revision, Revisions.Of(db, route)))
                {
                    return Error.Concurrency();
                }

                var joins = route.IsShared != request.IsShared;
                route.Rename(request.Name);
                route.Share(request.IsShared, me);
                var stages = await addressing.DescribeAsync(request.Stages, ct);
                if (!stages.IsSuccess)
                {
                    return stages.Error;
                }

                var conditional = await conditions.ReadAsync(stages.Value, route, request.ForTypeId, ct);
                if (!conditional.IsSuccess)
                {
                    return conditional.Error;
                }

                route.WriteFor(request.ForTypeId);
                route.SetStages(conditional.Value);
                route.SetSignature(request.Signature.Format, request.Signature.Packaging, request.Signature.Level, request.Signature.International == true);
                return await routes.CheckAsync(route, joins, ct) is { } refused
                    ? refused
                    : await routes.SaveAsync(route, AuditActions.SavedRouteUpdated, ct);
            },
            cancellationToken));
    }
}
