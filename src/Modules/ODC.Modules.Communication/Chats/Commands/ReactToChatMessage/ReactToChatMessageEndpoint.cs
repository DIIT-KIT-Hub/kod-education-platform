using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Reactions.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.ReactToChatMessage;

/// <summary>
/// <c>POST /api/v1/chats/{id}/messages/{messageId}/reactions/{kind}</c>.
/// </summary>
internal sealed class ReactToChatMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/messages/{messageId:guid}/reactions/{kind}", HandleAsync)
            .RequireRateLimiting(ChatRateLimitPolicies.ChatReactions);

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
