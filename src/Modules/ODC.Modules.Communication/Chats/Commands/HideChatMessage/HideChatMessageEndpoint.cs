using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.HideChatMessage;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class HideChatMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapPost("{id:guid}/messages/{messageId:guid}/hide", HandleAsync);
    }

    /// <summary>
    /// Hides a message for the current user.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The placeholder.</returns>
    private static async Task<Results<Ok<ChatMessageDto>, ProblemHttpResult>> HandleAsync(Guid id, Guid messageId, IRequestHandler<HideChatMessageCommand, Result<ChatMessageDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new HideChatMessageCommand(id, messageId), cancellationToken)).ToOk();
}
