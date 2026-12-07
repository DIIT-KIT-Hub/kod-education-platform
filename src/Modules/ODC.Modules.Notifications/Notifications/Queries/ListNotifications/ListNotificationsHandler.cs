using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Notifications.Notifications.Queries.ListNotifications;

/// <summary>
/// Reads the page from every organization of the user (each gives its newest notifications up to the end of the
/// page; they are merged by time).
/// </summary>
/// <param name="across">Reads the user's organizations.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ListNotificationsHandler(IAcrossOrganizations across, ICurrentUser currentUser) : IRequestHandler<ListNotificationsQuery, PagedResult<NotificationDto>>
{
    /// <inheritdoc />
    public async Task<PagedResult<NotificationDto>> HandleAsync(ListNotificationsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return PagedResult<NotificationDto>.Empty(request);
        }

        // Each organization reads every row up to the end of the page, so nothing is read past a far page.
        if (request.TooFarForMerge((await across.GetWorkplacesAsync(me, cancellationToken)).Count) is not null)
        {
            return PagedResult<NotificationDto>.Empty(request);
        }

        var unreadOnly = request.UnreadOnly == true;
        var upTo = request.CurrentPage * request.CurrentPageSize;
        var parts = await across.ReadEachAsync(
            me,
            async db =>
            {
                var notifications = db.Notifications.AsNoTracking().Where(n => n.UserId == me);
                if (unreadOnly)
                {
                    notifications = notifications.Where(static n => n.ReadAt == null);
                }

                var count = await notifications.CountAsync(cancellationToken);
                var newest = await notifications
                    .OrderByDescending(static n => n.CreatedAt)
                    .ThenByDescending(static n => n.Id)
                    .Take(upTo)
                    .Select(NotificationRows.Dto)
                    .ToListAsync(cancellationToken);
                return (Count: count, Newest: newest);
            },
            cancellationToken);

        var page = parts
            .SelectMany(static p => p.Value.Newest.Select(n => NotificationRows.In(n, p.Organization)))
            .OrderByDescending(static n => n.CreatedAt)
            .ThenByDescending(static n => n.Id)
            .Skip((request.CurrentPage - 1) * request.CurrentPageSize)
            .Take(request.CurrentPageSize)
            .ToList();
        return new PagedResult<NotificationDto>(page, request.CurrentPage, request.CurrentPageSize, parts.Sum(static p => p.Value.Count));
    }
}
