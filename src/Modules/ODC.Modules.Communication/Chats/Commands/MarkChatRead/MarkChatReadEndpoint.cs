using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Chats.Commands.MarkChatRead;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class MarkChatReadEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapPut("{id:guid}/read", HandleAsync);
    }

    /// <summary>
    /// Moves the read position of the current user.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="read">The last read number.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, ChatReadRequestDto read, IRequestHandler<MarkChatReadCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkChatReadCommand(id, read.Sequence), cancellationToken)).ToNoContent();
}
