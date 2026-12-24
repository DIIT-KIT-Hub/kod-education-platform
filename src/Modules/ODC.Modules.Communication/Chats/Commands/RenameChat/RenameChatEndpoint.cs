using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.RenameChat;

/// <summary>
/// <c>PUT /api/v1/chats/{id}/title</c>.
/// </summary>
internal sealed class RenameChatEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/title", HandleAsync)
            .RequireRateLimiting(ChatRateLimitPolicies.ChatChanges);

    /// <summary>
    /// Renames a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="title">The new title.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ChatTitleRequestDto title,
        IRequestHandler<RenameChatCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RenameChatCommand(id, title.Title), cancellationToken)).ToNoContent();
}
