using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Chats.Queries.GetChatMessages;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class GetChatMessagesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapGet("{id:guid}/messages", HandleAsync);
    }

    /// <summary>
    /// Gets one page of messages.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="before">The newest number to stop before (older messages).</param>
    /// <param name="after">The number to continue after (newer messages).</param>
    /// <param name="limit">The page size.</param>
    /// <returns>The page or the problem.</returns>
    private static async Task<Results<Ok<ChatMessagePageDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetChatMessagesQuery, Result<ChatMessagePageDto>> handler,
        CancellationToken cancellationToken,
        long? before = null,
        long? after = null,
        int limit = ChatService.PageSize)
        => (await handler.HandleAsync(new GetChatMessagesQuery(id, before, after, limit), cancellationToken)).ToOk();
}
