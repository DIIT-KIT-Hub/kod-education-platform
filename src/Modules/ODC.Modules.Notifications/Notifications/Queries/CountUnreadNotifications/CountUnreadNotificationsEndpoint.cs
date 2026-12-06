using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Notifications.Endpoints;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;

/// <summary>
/// <c>GET /api/v1/notifications/unread-count</c>.
/// </summary>
internal sealed class CountUnreadNotificationsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapNotifications().MapGet("unread-count", HandleAsync);

    /// <summary>
    /// Counts the unread notifications (the badge).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    private static async Task<Ok<UnreadCountResponseDto>> HandleAsync(IRequestHandler<CountUnreadNotificationsQuery, int> handler, CancellationToken cancellationToken)
        => TypedResults.Ok(new UnreadCountResponseDto(await handler.HandleAsync(new CountUnreadNotificationsQuery(), cancellationToken)));
}
