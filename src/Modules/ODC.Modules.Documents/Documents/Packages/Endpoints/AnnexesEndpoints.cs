using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Packages.Commands.RemoveAnnex;
using ODC.Modules.Documents.Documents.Packages.Commands.ReorderAnnexes;
using ODC.Modules.Documents.Documents.Packages.Commands.UpdateAnnex;
using ODC.Modules.Documents.Documents.Packages.Queries.ListAnnexes;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Packages.Endpoints;

/// <summary>
/// The annexes of a document, which move along its route with it.
/// </summary>
internal static class AnnexesEndpoints
{
    /// <summary>
    /// Maps the addresses under <c>/api/v1/documents/{id}/annexes</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAnnexes(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ListAnnexesEndpoint>()
            .MapEndpoint<AddAnnexEndpoint>()
            .MapEndpoint<ReorderAnnexesEndpoint>()
            .MapEndpoint<UpdateAnnexEndpoint>()
            .MapEndpoint<RemoveAnnexEndpoint>();
}
