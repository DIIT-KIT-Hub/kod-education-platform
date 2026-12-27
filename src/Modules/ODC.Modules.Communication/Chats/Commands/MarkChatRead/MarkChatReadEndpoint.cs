using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.MarkChatRead;

/// <summary>
/// <c>PUT /api/v1/chats/{id}/read</c>.
/// </summary>
internal sealed class MarkChatReadEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/read", HandleAsync)
            .WorksWhileReadOnly("a mark of what the person has read");

    /// <summary>
    /// Moves the read position of the current user.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="read">The last read number.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ChatReadRequestDto read,
        IRequestHandler<MarkChatReadCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkChatReadCommand(id, read.Sequence), cancellationToken)).ToNoContent();
}
