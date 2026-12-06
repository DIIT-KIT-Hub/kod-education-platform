using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.DeleteChat;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class DeleteChatEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapDelete("{id:guid}", HandleAsync);
    }

    /// <summary>
    /// Deletes a chat for everyone.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<DeleteChatCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteChatCommand(id), cancellationToken)).ToNoContent();
}
