using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocumentCandidates;

/// <summary>
/// <c>GET /api/v1/deal-rooms/{id}/document-candidates</c>.
/// </summary>
internal sealed class ListDealRoomDocumentCandidatesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/document-candidates", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage);

    /// <summary>
    /// Finds the newest documents the lead wrote or manages that are not in the room yet (at most 20).
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="search">A part of the title or the number.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents.</returns>
    private static async Task<Results<Ok<IReadOnlyList<DealRoomDocumentCandidateDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        string? search,
        IRequestHandler<ListDealRoomDocumentCandidatesQuery, Result<IReadOnlyList<DealRoomDocumentCandidateDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListDealRoomDocumentCandidatesQuery(id, search), cancellationToken)).ToOk();
}
