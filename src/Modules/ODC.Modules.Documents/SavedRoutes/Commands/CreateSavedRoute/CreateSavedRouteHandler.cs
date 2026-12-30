using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;

/// <summary>
/// Checks the route by the rules of a document's one and saves it in one transaction, which holds the types of documents the route
/// names. Nobody of another organization is admitted by it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="routes">The shared rules of the saved routes.</param>
/// <param name="addressing">The steps addressed to positions and groups.</param>
/// <param name="conditions">The conditions of the stages.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateSavedRouteHandler(OrganizationDbContext db, ICurrentUser currentUser, SavedRouteService routes, RouteAddressing addressing, RouteConditions conditions, IAuditLogger audit) : IRequestHandler<CreateSavedRouteCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateSavedRouteCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (request.IsShared && !routes.MayShare)
        {
            return SavedRouteService.CannotShare();
        }

        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                var route = new SavedRoute(me, request.Name, request.IsShared);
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
                if (await routes.CheckAsync(route, joins: true, ct) is { } refused)
                {
                    return refused;
                }

                db.SavedRoutes.Add(route);
                var saved = await routes.SaveAsync(route, AuditActions.SavedRouteCreated, ct);
                return saved.IsSuccess ? route.Id : saved.Error;
            },
            async (created, ct) => created.IsSuccess && await db.SavedRoutes.AnyAsync(r => r.Id == created.Value, ct),
            cancellationToken));
    }
}
