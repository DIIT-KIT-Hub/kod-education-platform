using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.GetDealRoom;

/// <summary>
/// <c>GET /api/v1/deal-rooms/{id}</c>.
/// </summary>
internal sealed class GetDealRoomEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Opens a deal room the user is in, or one of a unit whose deals they keep.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The room's card.</returns>
    private static async Task<Results<Ok<DealRoomDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDealRoomQuery, Result<DealRoomDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDealRoomQuery(id), cancellationToken)).ToOk();
}
