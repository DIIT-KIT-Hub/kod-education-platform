using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Communication.Chats.Queries.ListChats;

/// <summary>
/// <c>GET /api/v1/chats</c>.
/// </summary>
internal sealed class ListChatsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the chats of the current user.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chats.</returns>
    private static async Task<Ok<IReadOnlyList<ChatSummaryDto>>> HandleAsync(
        IRequestHandler<ListChatsQuery, IReadOnlyList<ChatSummaryDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListChatsQuery(), cancellationToken));
}
