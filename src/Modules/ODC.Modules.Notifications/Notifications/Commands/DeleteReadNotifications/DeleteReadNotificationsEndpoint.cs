using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Notifications.Endpoints;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Commands.DeleteReadNotifications;

/// <summary>
/// <c>DELETE /api/v1/notifications/read</c>.
/// </summary>
internal sealed class DeleteReadNotificationsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapNotifications().MapDelete("read", HandleAsync);

    /// <summary>
    /// Deletes the read notifications.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(IRequestHandler<DeleteReadNotificationsCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteReadNotificationsCommand(), cancellationToken)).ToNoContent();
}
