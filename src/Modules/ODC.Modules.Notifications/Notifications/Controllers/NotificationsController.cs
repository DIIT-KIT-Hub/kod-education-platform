using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Notifications.Notifications.Commands.DeleteNotification;
using ODC.Modules.Notifications.Notifications.Commands.DeleteReadNotifications;
using ODC.Modules.Notifications.Notifications.Commands.MarkAllNotificationsRead;
using ODC.Modules.Notifications.Notifications.Commands.MarkNotificationRead;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Controllers;

/// <summary>
/// The person's own notifications.
/// </summary>
[Route("api/v1/notifications")]
internal sealed class NotificationsController : ApiControllerBase
{
    /// <summary>
    /// Lists the notifications, the newest first.
    /// </summary>
    /// <param name="query">The paging and the filter.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    public async Task<Ok<PagedResult<NotificationDto>>> ListNotificationsAsync(
        [FromQuery] ListNotificationsQuery query,
        IRequestHandler<ListNotificationsQuery, PagedResult<NotificationDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));

    /// <summary>
    /// Counts the unread notifications (the badge).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    [HttpGet("unread-count")]
    public async Task<Ok<UnreadCountResponseDto>> CountUnreadNotificationsAsync(
        IRequestHandler<CountUnreadNotificationsQuery, int> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(new UnreadCountResponseDto(await handler.HandleAsync(new CountUnreadNotificationsQuery(), cancellationToken)));

    /// <summary>
    /// Marks a notification read.
    /// </summary>
    /// <param name="id">The notification.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}/read")]
    public async Task<Results<NoContent, ProblemHttpResult>> MarkNotificationReadAsync(
        Guid id,
        IRequestHandler<MarkNotificationReadCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkNotificationReadCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Marks every notification read.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    [HttpPut("read")]
    public async Task<Results<NoContent, ProblemHttpResult>> MarkAllNotificationsReadAsync(
        IRequestHandler<MarkAllNotificationsReadCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkAllNotificationsReadCommand(), cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes a notification.
    /// </summary>
    /// <param name="id">The notification.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteNotificationAsync(
        Guid id,
        IRequestHandler<DeleteNotificationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteNotificationCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes the read notifications.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    [HttpDelete("read")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteReadNotificationsAsync(
        IRequestHandler<DeleteReadNotificationsCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteReadNotificationsCommand(), cancellationToken)).ToNoContent();
}
