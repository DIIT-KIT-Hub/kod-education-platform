using ODC.Modules.Documents.Acquaintance.Commands.AddNewEmployees;
using ODC.Modules.Documents.Acquaintance.Commands.CloseAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.ConfirmAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.IssueAcquaintanceStatement;
using ODC.Modules.Documents.Acquaintance.Commands.RemindAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.SignAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;
using ODC.Modules.Documents.Acquaintance.Queries.CountAcquaintanceRecipients;
using ODC.Modules.Documents.Acquaintance.Queries.DownloadAcquaintanceSignature;
using ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;
using ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;
using ODC.Modules.Documents.Acquaintance.Queries.GetDocumentAcquaintance;
using ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;
using ODC.Modules.Documents.Acquaintance.Queries.PrintAcquaintanceSheet;
using ODC.Modules.Documents.Acquaintance.Queries.SearchAcquaintanceRecipients;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Acquaintance.Endpoints;

/// <summary>
/// The acquaintance of many people with a completed document.
/// </summary>
internal static class AcquaintanceEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents/{id}/acquaintance</c> and <c>/api/v1/acquaintance-recipients</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAcquaintance(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Acquaintance")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetDocumentAcquaintanceEndpoint>()
            .MapEndpoint<ConfirmAcquaintanceEndpoint>()
            .MapEndpoint<IssueAcquaintanceStatementEndpoint>()
            .MapEndpoint<SignAcquaintanceEndpoint>()
            .MapEndpoint<CountAcquaintanceRecipientsEndpoint>()
            .MapEndpoint<StartAcquaintanceEndpoint>()
            .MapEndpoint<GetAcquaintanceSheetEndpoint>()
            .MapEndpoint<ListAcquaintanceEntriesEndpoint>()
            .MapEndpoint<DownloadAcquaintanceSignatureEndpoint>()
            .MapEndpoint<AddNewEmployeesEndpoint>()
            .MapEndpoint<RemindAcquaintanceEndpoint>()
            .MapEndpoint<CloseAcquaintanceEndpoint>()
            .MapEndpoint<PrintAcquaintanceSheetEndpoint>()
            .MapEndpoint<OrderAcquaintanceSheetEndpoint>()
            .MapEndpoint<ExportAcquaintanceEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/acquaintance-recipients")
            .WithTags("Acquaintance")
            .MapEndpoint<SearchAcquaintanceRecipientsEndpoint>();
    }
}
