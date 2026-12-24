using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.CreateGroupChat;

/// <summary>
/// <c>POST /api/v1/chats</c>.
/// </summary>
internal sealed class CreateGroupChatEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(ChatRateLimitPolicies.ChatGroups);

    /// <summary>
    /// Creates a group chat.
    /// </summary>
    /// <param name="group">The title and the members.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the chat.</returns>
    private static async Task<Results<Created<ChatIdResponseDto>, ProblemHttpResult>> HandleAsync(
        CreateGroupChatRequestDto group,
        IRequestHandler<CreateGroupChatCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new CreateGroupChatCommand(group.Title, group.MemberIds), cancellationToken);
        return result.IsSuccess ? TypedResults.Created($"{ApiRoutes.Root}/chats/{result.Value}", new ChatIdResponseDto(result.Value)) : result.Error.ToProblem();
    }
}
