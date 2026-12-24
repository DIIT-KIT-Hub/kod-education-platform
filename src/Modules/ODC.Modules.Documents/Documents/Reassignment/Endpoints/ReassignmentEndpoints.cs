using ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;
using ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;
using ODC.Modules.Documents.Documents.Reassignment.Queries.SearchReassignmentPeople;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Reassignment.Endpoints;

/// <summary>
/// The replacement of an executor on the routes that still wait for them.
/// </summary>
internal static class ReassignmentEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/document-reassignments</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentReassignment(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/document-reassignments")
            .WithTags("DocumentReassignments")
            .RequirePermission(Permissions.Documents.Manage)
            .MapEndpoint<PreviewReassignmentEndpoint>()
            .MapEndpoint<SearchReassignmentPeopleEndpoint>()
            .MapEndpoint<ReassignDocumentsEndpoint>();
}
