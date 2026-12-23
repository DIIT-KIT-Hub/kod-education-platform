using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.ClearChatHistory;

/// <summary>
/// <c>POST /api/v1/chats/{id}/clear</c>.
/// </summary>
internal sealed class ClearChatHistoryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/clear", HandleAsync);

    /// <summary>
    /// Clears the history for the current user.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ClearChatHistoryCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ClearChatHistoryCommand(id), cancellationToken)).ToNoContent();
}
