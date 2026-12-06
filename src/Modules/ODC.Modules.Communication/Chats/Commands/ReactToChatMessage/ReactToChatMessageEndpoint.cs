using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Reactions;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.ReactToChatMessage;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class ReactToChatMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapPost("{id:guid}/messages/{messageId:guid}/reactions/{kind}", HandleAsync);
    }

    /// <summary>
    /// Sets the current user's reaction to a message.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="kind">The reaction.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changed message.</returns>
    private static async Task<Results<Ok<ChatMessageDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid messageId,
        ReactionKind kind,
        IRequestHandler<ReactToChatMessageCommand, Result<ChatMessageDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReactToChatMessageCommand(id, messageId, kind), cancellationToken)).ToOk();
}
