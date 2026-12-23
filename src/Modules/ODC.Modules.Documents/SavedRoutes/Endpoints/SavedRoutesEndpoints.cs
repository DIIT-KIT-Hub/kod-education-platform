using ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Commands.DeleteSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.SavedRoutes.Endpoints;

/// <summary>
/// The saved signing routes: a person's own and the shared ones of the organization.
/// </summary>
internal static class SavedRoutesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/saved-routes</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapSavedRoutes(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/saved-routes")
            .WithTags("SavedRoutes")
            .RequirePermission(Permissions.Documents.Create)
            .MapEndpoint<ListSavedRoutesEndpoint>()
            .MapEndpoint<CreateSavedRouteEndpoint>()
            .MapEndpoint<UpdateSavedRouteEndpoint>()
            .MapEndpoint<DeleteSavedRouteEndpoint>();
}
