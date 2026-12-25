using ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;
using ODC.Modules.Documents.Packs.Queries.GetDocumentPack;
using ODC.Modules.Documents.Packs.Queries.ListDocumentPacks;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Packs.Endpoints;

/// <summary>
/// The ready-made packs of document types.
/// </summary>
internal static class DocumentPacksEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/document-packs</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentPacks(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/document-packs")
            .WithTags("DocumentPacks")
            .RequirePermission(Permissions.Documents.ManageTypes)
            .MapEndpoint<ListDocumentPacksEndpoint>()
            .MapEndpoint<GetDocumentPackEndpoint>()
            .MapEndpoint<InstallDocumentPackEndpoint>();
}
