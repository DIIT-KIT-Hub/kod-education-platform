using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// The current user's notifications as the slices of this feature change them: finds the user's own notification and
/// saves changes, telling the user's other pages the new unread count.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="events">Delivers the unread count to the open pages.</param>
/// <param name="across">Reads the user's organizations (the unread count covers all of them).</param>
internal sealed class NotificationInbox(OrganizationDbContext db, ICurrentUser currentUser, INotificationEvents events, IAcrossOrganizations across)
{
    /// <summary>
    /// The error of a notification the current user does not have.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Сповіщення не знайдено."));

    /// <summary>
    /// Loads a notification of the current user for a change.
    /// </summary>
    /// <param name="id">The notification.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked notification, or <see langword="null"/>.</returns>
    public async Task<Notification?> FindOwnAsync(Guid id, CancellationToken cancellationToken)
        => currentUser.Id is { } me ? await db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == me, cancellationToken) : null;

    /// <summary>
    /// Counts the unread notifications of the current user in all their organizations.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    public async Task<int> CountUnreadAsync(CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return 0;
        }

        var counts = await across.ReadEachAsync(me, other => other.Notifications.CountAsync(n => n.UserId == me && n.ReadAt == null, cancellationToken), cancellationToken);
        return counts.Sum(static c => c.Value);
    }

    /// <summary>
    /// Changes the notifications of the current user in all their organizations and tells the user's pages the new
    /// unread count.
    /// </summary>
    /// <param name="change">Changes the user's notifications in one organization's database (and saves).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every organization is done.</returns>
    public async Task ChangeEverywhereAsync(Func<OrganizationDbContext, Guid, Task> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (currentUser.Id is not { } me)
        {
            return;
        }

        await across.RunInEachAsync(me, other => change(other, me), cancellationToken);
        events.Changed(me, await CountUnreadAsync(cancellationToken));
    }

    /// <summary>
    /// Saves the changes and tells the pages of the user the new unread count.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        await db.SaveChangesAsync(cancellationToken);
        if (currentUser.Id is { } me)
        {
            events.Changed(me, await CountUnreadAsync(cancellationToken));
        }
    }
}
