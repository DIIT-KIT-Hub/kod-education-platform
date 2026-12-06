using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Notifications.Endpoints;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Commands.DeleteNotification;

/// <summary>
/// <c>DELETE /api/v1/notifications/{id}</c>.
/// </summary>
internal sealed class DeleteNotificationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapNotifications().MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Deletes a notification.
    /// </summary>
    /// <param name="id">The notification.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<DeleteNotificationCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteNotificationCommand(id), cancellationToken)).ToNoContent();
}
