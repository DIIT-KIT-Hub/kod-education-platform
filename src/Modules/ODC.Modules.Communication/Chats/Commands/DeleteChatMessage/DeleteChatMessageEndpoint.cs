using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.DeleteChatMessage;

/// <summary>
/// <c>DELETE /api/v1/chats/{id}/messages/{messageId}</c>.
/// </summary>
internal sealed class DeleteChatMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/messages/{messageId:guid}", HandleAsync);

    /// <summary>
    /// Deletes an own message for everyone.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid messageId,
        IRequestHandler<DeleteChatMessageCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteChatMessageCommand(id, messageId), cancellationToken)).ToNoContent();
}
