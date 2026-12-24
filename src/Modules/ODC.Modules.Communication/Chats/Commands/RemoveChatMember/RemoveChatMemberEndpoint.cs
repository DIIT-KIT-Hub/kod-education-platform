using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.RemoveChatMember;

/// <summary>
/// <c>DELETE /api/v1/chats/{id}/members/{userId}</c>.
/// </summary>
internal sealed class RemoveChatMemberEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/members/{userId:guid}", HandleAsync)
            .RequireRateLimiting(ChatRateLimitPolicies.ChatChanges);

    /// <summary>
    /// Removes a member or leaves a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="userId">The member.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid userId,
        IRequestHandler<RemoveChatMemberCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveChatMemberCommand(id, userId), cancellationToken)).ToNoContent();
}
