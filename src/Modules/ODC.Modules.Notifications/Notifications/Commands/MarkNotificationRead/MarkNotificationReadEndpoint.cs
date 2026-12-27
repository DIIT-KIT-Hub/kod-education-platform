using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Commands.MarkNotificationRead;

/// <summary>
/// <c>PUT /api/v1/notifications/{id}/read</c>.
/// </summary>
internal sealed class MarkNotificationReadEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/read", HandleAsync)
            .WorksWhileReadOnly("a mark of what the person has read");

    /// <summary>
    /// Marks a notification read.
    /// </summary>
    /// <param name="id">The notification.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<MarkNotificationReadCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkNotificationReadCommand(id), cancellationToken)).ToNoContent();
}
