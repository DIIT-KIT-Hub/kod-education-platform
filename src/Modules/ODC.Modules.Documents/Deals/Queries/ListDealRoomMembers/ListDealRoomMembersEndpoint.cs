using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomMembers;

/// <summary>
/// <c>GET /api/v1/deal-rooms/{id}/members</c>.
/// </summary>
internal sealed class ListDealRoomMembersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/members", HandleAsync);

    /// <summary>
    /// Lists the people in a deal room, the leads first. No address of anybody is told.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private static async Task<Results<Ok<IReadOnlyList<DealRoomMemberDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListDealRoomMembersQuery, Result<IReadOnlyList<DealRoomMemberDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListDealRoomMembersQuery(id), cancellationToken)).ToOk();
}
