using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.EditChatMessage;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class EditChatMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapPut("{id:guid}/messages/{messageId:guid}", HandleAsync);
    }

    /// <summary>
    /// Edits an own message.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="message">The new text.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changed message.</returns>
    private static async Task<Results<Ok<ChatMessageDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid messageId,
        ChatMessageRequestDto message,
        IRequestHandler<EditChatMessageCommand, Result<ChatMessageDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EditChatMessageCommand(id, messageId, message.Body), cancellationToken)).ToOk();
}
