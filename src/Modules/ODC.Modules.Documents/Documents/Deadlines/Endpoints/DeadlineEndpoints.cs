using ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;
using ODC.Modules.Documents.Documents.Deadlines.Queries.GetDocumentsOverview;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Deadlines.Endpoints;

/// <summary>
/// The deadlines of documents: moving one, and the overview for those who manage documents.
/// </summary>
internal static class DeadlineEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents/{id}/deadline</c> and <c>/api/v1/documents/overview</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDeadlines(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<MoveDeadlineEndpoint>()
            .MapEndpoint<GetDocumentsOverviewEndpoint>();
}
