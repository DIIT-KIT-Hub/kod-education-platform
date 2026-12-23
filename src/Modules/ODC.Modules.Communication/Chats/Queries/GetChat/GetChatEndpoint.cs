using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Queries.GetChat;

/// <summary>
/// <c>GET /api/v1/chats/{id}</c>.
/// </summary>
internal sealed class GetChatEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Gets a chat with its members.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chat or the problem.</returns>
    private static async Task<Results<Ok<ChatDetailsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetChatQuery, Result<ChatDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetChatQuery(id), cancellationToken)).ToOk();
}
