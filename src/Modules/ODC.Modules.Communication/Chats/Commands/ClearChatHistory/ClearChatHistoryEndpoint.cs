using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.ClearChatHistory;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class ClearChatHistoryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapPost("{id:guid}/clear", HandleAsync);
    }

    /// <summary>
    /// Clears the history for the current user.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<ClearChatHistoryCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ClearChatHistoryCommand(id), cancellationToken)).ToNoContent();
}
