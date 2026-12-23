using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.ForwardChatMessages;

/// <summary>
/// <c>POST /api/v1/chats/{id}/forward</c>.
/// </summary>
internal sealed class ForwardChatMessagesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/forward", HandleAsync)
            .RequireRateLimiting(ChatRateLimitPolicies.ChatMessages);

    /// <summary>
    /// Forwards messages of another chat into this one.
    /// </summary>
    /// <param name="id">The target chat.</param>
    /// <param name="forward">The source chat and the messages.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new messages.</returns>
    private static async Task<Results<Ok<IReadOnlyList<ChatMessageDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        ForwardChatMessagesRequestDto forward,
        IRequestHandler<ForwardChatMessagesCommand, Result<IReadOnlyList<ChatMessageDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ForwardChatMessagesCommand(id, forward.SourceChatId, forward.MessageIds), cancellationToken)).ToOk();
}
