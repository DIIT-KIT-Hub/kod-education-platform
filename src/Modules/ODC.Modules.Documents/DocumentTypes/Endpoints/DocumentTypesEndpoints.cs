using ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Queries.ListDocumentTypes;
using ODC.Modules.Documents.DocumentTypes.Queries.ListManagedDocumentTypes;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.DocumentTypes.Endpoints;

/// <summary>
/// The types of documents of the organization.
/// </summary>
internal static class DocumentTypesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/document-types</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentTypes(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/document-types")
            .WithTags("DocumentTypes")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ListDocumentTypesEndpoint>()
            .MapEndpoint<ListManagedDocumentTypesEndpoint>()
            .MapEndpoint<CreateDocumentTypeEndpoint>()
            .MapEndpoint<UpdateDocumentTypeEndpoint>()
            .MapEndpoint<DeleteDocumentTypeEndpoint>();
}
