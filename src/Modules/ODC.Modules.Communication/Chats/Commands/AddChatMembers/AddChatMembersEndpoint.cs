using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Chats.Commands.AddChatMembers;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class AddChatMembersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapPost("{id:guid}/members", HandleAsync);
    }

    /// <summary>
    /// Adds people to a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="members">The people.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, ChatMembersRequestDto members, IRequestHandler<AddChatMembersCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddChatMembersCommand(id, members.UserIds), cancellationToken)).ToNoContent();
}
