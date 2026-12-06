using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.DeleteChatMessage;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class DeleteChatMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapDelete("{id:guid}/messages/{messageId:guid}", HandleAsync);
    }

    /// <summary>
    /// Deletes an own message for everyone.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, Guid messageId, IRequestHandler<DeleteChatMessageCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteChatMessageCommand(id, messageId), cancellationToken)).ToNoContent();
}
