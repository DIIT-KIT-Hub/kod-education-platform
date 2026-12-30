using ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;
using ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintVerificationProtocol;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.PrintedForms.Endpoints;

/// <summary>
/// The sheets of a document the cabinet prints.
/// </summary>
internal static class PrintedFormsEndpoints
{
    /// <summary>
    /// Maps the addresses under <c>/api/v1/documents/{id}</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapPrintedForms(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .MapEndpoint<PrintSignatureSheetEndpoint>()
            .MapEndpoint<OrderSignatureSheetEndpoint>()
            .MapEndpoint<OrderVerificationProtocolEndpoint>()
            .MapEndpoint<PrintVerificationProtocolEndpoint>();
}
