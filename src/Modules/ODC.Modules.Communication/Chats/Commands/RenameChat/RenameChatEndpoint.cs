using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Chats.Commands.RenameChat;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class RenameChatEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapPut("{id:guid}/title", HandleAsync);
    }

    /// <summary>
    /// Renames a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="title">The new title.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, ChatTitleRequestDto title, IRequestHandler<RenameChatCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RenameChatCommand(id, title.Title), cancellationToken)).ToNoContent();
}
