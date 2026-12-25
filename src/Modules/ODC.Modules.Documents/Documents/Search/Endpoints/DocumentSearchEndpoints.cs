using ODC.Modules.Documents.Documents.Search.Commands.RebuildSearchIndex;
using ODC.Modules.Documents.Documents.Search.Queries.GetSearchIndex;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Search.Endpoints;

/// <summary>
/// The index of the documents' texts, for those who manage documents. The search itself is the register's.
/// </summary>
internal static class DocumentSearchEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents/search-index</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentSearch(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetSearchIndexEndpoint>()
            .MapEndpoint<RebuildSearchIndexEndpoint>();
}
