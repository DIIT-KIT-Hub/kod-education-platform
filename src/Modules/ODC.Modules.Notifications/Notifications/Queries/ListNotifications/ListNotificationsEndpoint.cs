using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Endpoints;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Notifications.Notifications.Queries.ListNotifications;

/// <summary>
/// <c>GET /api/v1/notifications</c>.
/// </summary>
internal sealed class ListNotificationsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapNotifications().MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the notifications, the newest first.
    /// </summary>
    /// <param name="query">The paging and the filter.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<NotificationDto>>> HandleAsync(
        [AsParameters] ListNotificationsQuery query,
        IRequestHandler<ListNotificationsQuery, PagedResult<NotificationDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
}
