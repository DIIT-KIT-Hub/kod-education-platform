using ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.DeclineApproval;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.RestoreDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Queries.ListDocumentTags;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Endpoints;

/// <summary>
/// Documents, their signing routes, the signing turn, the signatures and the files.
/// </summary>
internal static class DocumentsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocuments(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ListDocumentsEndpoint>()
            .MapEndpoint<ListDocumentTagsEndpoint>()
            .MapEndpoint<GetDocumentEndpoint>()
            .MapEndpoint<ListDocumentSignaturesEndpoint>()
            .MapEndpoint<GetDocumentForEditEndpoint>()
            .MapEndpoint<ListAuthorUnitsEndpoint>()
            .MapEndpoint<ListSignersEndpoint>()
            .MapEndpoint<CreateDocumentEndpoint>()
            .MapEndpoint<UpdateDocumentEndpoint>()
            .MapEndpoint<ChangeDocumentStatusEndpoint>()
            .MapEndpoint<RestoreDocumentEndpoint>()
            .MapEndpoint<DeleteDocumentEndpoint>()
            .MapEndpoint<BeginSigningTurnEndpoint>()
            .MapEndpoint<EndSigningTurnEndpoint>()
            .MapEndpoint<AddSignatureEndpoint>()
            .MapEndpoint<RejectDocumentEndpoint>()
            .MapEndpoint<ApproveDocumentEndpoint>()
            .MapEndpoint<DeclineApprovalEndpoint>()
            .MapEndpoint<AcknowledgeDocumentEndpoint>()
            .MapEndpoint<DownloadAnnulledSignatureEndpoint>()
            .MapEndpoint<DownloadAnnulledVersionEndpoint>()
            .MapEndpoint<DownloadDocumentFileEndpoint>()
            .MapEndpoint<DownloadDocumentSignatureEndpoint>();
}
