using ODC.Modules.Documents.Resolutions.Commands.AcceptReport;
using ODC.Modules.Documents.Resolutions.Commands.CancelResolution;
using ODC.Modules.Documents.Resolutions.Commands.ChangeAssignees;
using ODC.Modules.Documents.Resolutions.Commands.ChangeControl;
using ODC.Modules.Documents.Resolutions.Commands.CreateResolution;
using ODC.Modules.Documents.Resolutions.Commands.DelegateResolution;
using ODC.Modules.Documents.Resolutions.Commands.IssueResolutionStatement;
using ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;
using ODC.Modules.Documents.Resolutions.Commands.ReportResolution;
using ODC.Modules.Documents.Resolutions.Commands.ReturnReport;
using ODC.Modules.Documents.Resolutions.Commands.SignResolution;
using ODC.Modules.Documents.Resolutions.Queries.DownloadResolutionSignature;
using ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;
using ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;
using ODC.Modules.Documents.Resolutions.Queries.GetDocumentResolutions;
using ODC.Modules.Documents.Resolutions.Queries.GetResolutionDueDay;
using ODC.Modules.Documents.Resolutions.Queries.GetResolutionSignature;
using ODC.Modules.Documents.Resolutions.Queries.ListControlRemovals;
using ODC.Modules.Documents.Resolutions.Queries.ListResolutions;
using ODC.Modules.Documents.Resolutions.Queries.SearchAssignees;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Resolutions.Endpoints;

/// <summary>
/// The resolutions of documents: those of one document, what is done with each, and their lists.
/// </summary>
internal static class ResolutionEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents/{id}/resolutions</c> and <c>/api/v1/resolutions</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapResolutions(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/documents/{{id:guid}}/resolutions")
            .WithTags("Resolutions")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetDocumentResolutionsEndpoint>()
            .MapEndpoint<CreateResolutionEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/resolutions")
            .WithTags("Resolutions")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ListResolutionsEndpoint>()
            .MapEndpoint<GetControlBoardEndpoint>()
            .MapEndpoint<ListControlRemovalsEndpoint>()
            .MapEndpoint<GetResolutionDueDayEndpoint>()
            .MapEndpoint<SearchAssigneesEndpoint>()
            .MapEndpoint<ExportResolutionsEndpoint>()
            .MapEndpoint<DelegateResolutionEndpoint>()
            .MapEndpoint<ReportResolutionEndpoint>()
            .MapEndpoint<AcceptReportEndpoint>()
            .MapEndpoint<ReturnReportEndpoint>()
            .MapEndpoint<CancelResolutionEndpoint>()
            .MapEndpoint<MoveResolutionDueEndpoint>()
            .MapEndpoint<ChangeControlEndpoint>()
            .MapEndpoint<ChangeAssigneesEndpoint>()
            .MapEndpoint<IssueResolutionStatementEndpoint>()
            .MapEndpoint<SignResolutionEndpoint>()
            .MapEndpoint<GetResolutionSignatureEndpoint>()
            .MapEndpoint<DownloadResolutionSignatureEndpoint>();
    }
}
