using ODC.Modules.Documents.Documents.Import.Commands.ImportDocuments;
using ODC.Modules.Documents.Documents.Import.Commands.RecheckImport;
using ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanEtsiReport;
using ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanPdfReport;
using ODC.Modules.Documents.Documents.Import.Queries.DownloadImportContainer;
using ODC.Modules.Documents.Documents.Import.Queries.GetDocumentImport;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Import.Endpoints;

/// <summary>
/// The import of documents signed elsewhere.
/// </summary>
internal static class DocumentImportEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/document-imports</c> and what the card of a document tells of its import.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentImport(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/document-imports")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.Import)
            .MapEndpoint<ImportDocumentsEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetDocumentImportEndpoint>()
            .MapEndpoint<DownloadImportContainerEndpoint>()
            .MapEndpoint<DownloadEuropeanEtsiReportEndpoint>()
            .MapEndpoint<DownloadEuropeanPdfReportEndpoint>()
            .MapEndpoint<RecheckImportEndpoint>();
    }
}
