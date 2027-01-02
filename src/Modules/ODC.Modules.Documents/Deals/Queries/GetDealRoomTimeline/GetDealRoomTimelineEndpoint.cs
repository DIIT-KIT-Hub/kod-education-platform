using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.GetDealRoomTimeline;

/// <summary>
/// <c>GET /api/v1/deal-rooms/{id}/timeline</c>.
/// </summary>
internal sealed class GetDealRoomTimelineEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/timeline", HandleAsync);

    /// <summary>
    /// Lists what happened in a deal room and to its documents, the newest first (30 a page). A member reads what happened
    /// since they joined.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="page">The page (from 1).</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<DealRoomTimelineDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDealRoomTimelineQuery, Result<DealRoomTimelineDto>> handler,
        CancellationToken cancellationToken,
        int page = 1)
        => (await handler.HandleAsync(new GetDealRoomTimelineQuery(id, page), cancellationToken)).ToOk();
}
