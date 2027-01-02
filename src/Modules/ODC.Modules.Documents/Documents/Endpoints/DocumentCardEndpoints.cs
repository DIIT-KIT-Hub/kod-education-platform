using ODC.Modules.Documents.Deals.Queries.ListRoomsOfDocument;
using ODC.Modules.Documents.Documents.Comments.Commands.AddDocumentComment;
using ODC.Modules.Documents.Documents.Comments.Commands.DeleteDocumentComment;
using ODC.Modules.Documents.Documents.Comments.Commands.EditDocumentComment;
using ODC.Modules.Documents.Documents.Comments.Queries.ListDocumentComments;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;
using ODC.Modules.Documents.Documents.Links.Commands.RemoveDocumentLink;
using ODC.Modules.Documents.Documents.Links.Queries.ListDocumentLinks;
using ODC.Modules.Documents.Documents.Views.Commands.RecordDocumentView;
using ODC.Modules.Documents.Documents.Views.Queries.ListDocumentViews;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Endpoints;

/// <summary>
/// The sections of a document's card: its history, who opened it, its links and comments.
/// </summary>
internal static class DocumentCardEndpoints
{
    /// <summary>
    /// Maps the addresses under <c>/api/v1/documents/{id}</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentCard(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetDocumentHistoryEndpoint>()
            .MapEndpoint<RecordDocumentViewEndpoint>()
            .MapEndpoint<ListDocumentViewsEndpoint>()
            .MapEndpoint<ListRoomsOfDocumentEndpoint>()
            .MapEndpoint<ListDocumentLinksEndpoint>()
            .MapEndpoint<AddDocumentLinkEndpoint>()
            .MapEndpoint<RemoveDocumentLinkEndpoint>()
            .MapEndpoint<ListDocumentCommentsEndpoint>()
            .MapEndpoint<AddDocumentCommentEndpoint>()
            .MapEndpoint<EditDocumentCommentEndpoint>()
            .MapEndpoint<DeleteDocumentCommentEndpoint>();
}
