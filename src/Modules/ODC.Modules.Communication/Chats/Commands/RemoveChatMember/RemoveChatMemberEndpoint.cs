using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.RemoveChatMember;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class RemoveChatMemberEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapDelete("{id:guid}/members/{userId:guid}", HandleAsync);
    }

    /// <summary>
    /// Removes a member or leaves a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="userId">The member.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, Guid userId, IRequestHandler<RemoveChatMemberCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveChatMemberCommand(id, userId), cancellationToken)).ToNoContent();
}
