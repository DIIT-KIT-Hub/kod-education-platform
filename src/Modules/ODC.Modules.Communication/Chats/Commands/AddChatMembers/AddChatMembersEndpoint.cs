using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.AddChatMembers;

/// <summary>
/// <c>POST /api/v1/chats/{id}/members</c>.
/// </summary>
internal sealed class AddChatMembersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/members", HandleAsync)
            .RequireRateLimiting(ChatRateLimitPolicies.ChatChanges);

    /// <summary>
    /// Adds people to a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="members">The people.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ChatMembersRequestDto members,
        IRequestHandler<AddChatMembersCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddChatMembersCommand(id, members.UserIds), cancellationToken)).ToNoContent();
}
