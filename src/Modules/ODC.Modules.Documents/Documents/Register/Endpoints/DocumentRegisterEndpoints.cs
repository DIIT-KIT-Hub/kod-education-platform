using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.Documents.Register.Queries.ListRegisterPeople;
using ODC.Modules.Documents.Documents.Register.Queries.ListRegisterUnits;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Register.Endpoints;

/// <summary>
/// What the filters of the document register offer, and its export.
/// </summary>
internal static class DocumentRegisterEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents/filter-people</c>, <c>/api/v1/documents/filter-units</c> and
    /// <c>/api/v1/document-exports</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentRegister(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ListRegisterPeopleEndpoint>()
            .MapEndpoint<ListRegisterUnitsEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/document-exports")
            .WithTags("Documents")
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ExportDocumentsEndpoint>();
    }
}
