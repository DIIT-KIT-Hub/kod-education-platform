using ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentCapture;
using ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentChecks;
using ODC.Modules.Documents.Documents.Capture.Queries.ReadNewFile;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Capture.Endpoints;

/// <summary>
/// The proposals read in the files of documents, and what the cabinet looks for in them.
/// </summary>
internal static class CaptureEndpoints
{
    /// <summary>
    /// Maps the reading of a new file, of the file of a document and its checks; the reading of a received file stands with
    /// the registration.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentCapture(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.Create)
            .MapEndpoint<ReadNewFileEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetDocumentCaptureEndpoint>()
            .MapEndpoint<GetDocumentChecksEndpoint>();
    }
}
