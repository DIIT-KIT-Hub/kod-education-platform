using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;

/// <summary>
/// Checks the route by the rules of a document's one and saves it. Nobody of another organization is admitted by it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="routes">The shared rules of the saved routes.</param>
/// <param name="addressing">The steps addressed to positions and groups.</param>
/// <param name="conditions">The conditions of the stages.</param>
internal sealed class CreateSavedRouteHandler(OrganizationDbContext db, ICurrentUser currentUser, SavedRouteService routes, RouteAddressing addressing, RouteConditions conditions) : IRequestHandler<CreateSavedRouteCommand, Result<Guid>>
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

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var route = new SavedRoute(me, request.Name, request.IsShared);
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
            if (await routes.CheckAsync(route, joins: true, cancellationToken) is { } refused)
            {
                return refused;
            }

            db.SavedRoutes.Add(route);
            var saved = await routes.SaveAsync(route, AuditActions.SavedRouteCreated, cancellationToken);
            return saved.IsSuccess ? route.Id : saved.Error;
        });
    }
}
