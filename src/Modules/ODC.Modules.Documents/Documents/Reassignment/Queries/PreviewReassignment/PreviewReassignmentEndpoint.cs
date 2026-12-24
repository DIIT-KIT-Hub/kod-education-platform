using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;

/// <summary>
/// <c>GET /api/v1/document-reassignments/preview</c>.
/// </summary>
internal sealed class PreviewReassignmentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("preview", HandleAsync)
            .RequirePermission(Permissions.Documents.Manage)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Lists the documents on whose routes a person is still awaited, with those another person cannot take over.
    /// </summary>
    /// <param name="query">The two people and the page.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents, those sent first before the others.</returns>
    private static async Task<Results<Ok<PagedResult<ReassignableDocumentDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] PreviewReassignmentQuery query,
        IRequestHandler<PreviewReassignmentQuery, Result<PagedResult<ReassignableDocumentDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
