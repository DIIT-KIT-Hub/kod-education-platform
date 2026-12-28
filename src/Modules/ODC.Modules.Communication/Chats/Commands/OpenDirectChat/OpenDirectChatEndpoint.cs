using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.OpenDirectChat;

/// <summary>
/// <c>POST /api/v1/chats/direct</c>.
/// </summary>
internal sealed class OpenDirectChatEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("direct", HandleAsync)
            .RequireRateLimiting(ChatRateLimitPolicies.ChatChanges);

    /// <summary>
    /// Opens the one-to-one chat with a person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chat.</returns>
    private static async Task<Results<Ok<ChatIdResponseDto>, ProblemHttpResult>> HandleAsync(
        OpenDirectChatRequestDto person,
        IRequestHandler<OpenDirectChatCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new OpenDirectChatCommand(person.UserId, person.Email), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(new ChatIdResponseDto(result.Value)) : result.Error.ToProblem();
    }
}
