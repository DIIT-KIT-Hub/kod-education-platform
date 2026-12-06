using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Notifications.Endpoints;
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
    public void Map(IEndpointRouteBuilder api) => api.MapNotifications().MapPut("{id:guid}/read", HandleAsync);

    /// <summary>
    /// Marks a notification read.
    /// </summary>
    /// <param name="id">The notification.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<MarkNotificationReadCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkNotificationReadCommand(id), cancellationToken)).ToNoContent();
}
