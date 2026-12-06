using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Chats.Queries.GetChat;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class GetChatEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatRoom.MapChats(api).MapGet("{id:guid}", HandleAsync);
    }

    /// <summary>
    /// Gets a chat with its members.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chat or the problem.</returns>
    private static async Task<Results<Ok<ChatDetails>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<GetChatQuery, Result<ChatDetails>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetChatQuery(id), cancellationToken)).ToOk();
}
