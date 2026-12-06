using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// Default <see cref="INotifier"/>.
/// </summary>
/// <param name="services">The scope's services: the organization's database is taken only when something is written
/// there (a reaction in the master database's scope notifies in the recipients' organizations and has none).</param>
/// <param name="events">Delivers notifications to the open pages.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="organization">The organization the notifications are saved in (named in what the pages receive).</param>
/// <param name="across">Reaches the other organizations of the recipients.</param>
/// <param name="delivered">The outbox message being delivered: a second delivery notifies nobody twice.</param>
internal sealed partial class Notifier(
    IServiceProvider services,
    INotificationEvents events,
    TimeProvider timeProvider,
    ILogger<Notifier> logger,
    OrganizationContext organization,
    IAcrossOrganizations across,
    DeliveredMessage delivered) : INotifier
{
    /// <summary>
    /// Gets the database of the scope's organization (its earlier changes are already saved by the caller).
    /// </summary>
    private OrganizationDbContext Db => services.GetRequiredService<OrganizationDbContext>();

    /// <inheritdoc />
    public async Task NotifyAsync(NotificationDraft draft, IReadOnlyCollection<Guid> recipients, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(recipients);
        var wanted = recipients.Where(id => id != draft.ActorId).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        var origin = draft.OriginId ?? delivered.Id;
        try
        {
            var users = await Db.Members.Where(u => wanted.Contains(u.Id) && u.IsActive).Select(static u => u.Id).ToListAsync(cancellationToken);
            if (origin is { } message)
            {
                // A second delivery of the message (a retry, or the dispatcher after a delivery that lost its inbox row).
                var had = await Db.Notifications.Where(n => n.OriginId == message && n.Kind == draft.Kind && users.Contains(n.UserId)).Select(static n => n.UserId).ToListAsync(cancellationToken);
                users = [.. users.Except(had)];
            }

            if (draft.OnceSince is { } since)
            {
                var told = await Db.Notifications
                    .Where(n => users.Contains(n.UserId) && n.EntityId == draft.EntityId && n.Kind == draft.Kind && n.CreatedAt >= since)
                    .Select(static n => n.UserId)
                    .ToListAsync(cancellationToken);
                users = [.. users.Except(told)];
            }

            if (users.Count == 0)
            {
                return;
            }

            var collected = draft.Collect
                ? await Db.Notifications
                    .Where(n => users.Contains(n.UserId) && n.EntityId == draft.EntityId && n.Kind == draft.Kind && n.ReadAt == null)
                    .ToListAsync(cancellationToken)
                : [];

            // The actor may work elsewhere (a request to the support from another organization reaches a handler in their
            // home organization): a notification there names no actor rather than one this database does not know.
            var actor = draft.ActorId is { } actorId && await Db.Members.AnyAsync(m => m.Id == actorId, cancellationToken) ? draft.ActorId : null;
            var moment = timeProvider.GetUtcNow();
            var changed = new List<Guid>();
            foreach (var user in users)
            {
                if (collected.Find(n => n.UserId == user) is { } existing)
                {
                    existing.Repeat(actor, draft.Subject, draft.Preview, moment, origin);
                    changed.Add(existing.Id);
                    continue;
                }

                var notification = new Notification(user, draft.Kind, actor, draft.EntityId, draft.Subject, draft.Preview, draft.Code, draft.Link, moment, origin);
                Db.Notifications.Add(notification);
                changed.Add(notification.Id);
            }

            await Db.SaveChangesAsync(cancellationToken);
            await PublishAsync(changed, cancellationToken);
        }
        catch
        {
            // The outbox tries the message again: what was saved is found by its origin then.
            Db.DiscardChanges();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task NotifyWhereTheyWorkAsync(NotificationDraft draft, IReadOnlyCollection<Guid> recipients, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(recipients);
        draft = draft with { OriginId = draft.OriginId ?? delivered.Id };
        var here = organization.Current;
        var groups = new Dictionary<Guid, (Organization Organization, List<Guid> People)>();
        foreach (var recipient in recipients.Distinct())
        {
            if ((await across.GetHomeAsync(recipient, cancellationToken) ?? here) is not { } home)
            {
                continue;
            }

            if (!groups.TryGetValue(home.Id, out var group))
            {
                group = (home, []);
                groups[home.Id] = group;
            }

            group.People.Add(recipient);
        }

        foreach (var (home, people) in groups.Values)
        {
            if (home.Id == here?.Id)
            {
                await NotifyAsync(draft, people, cancellationToken);
            }
            else
            {
                await across.RunInAsync(home, services => services.GetRequiredService<INotifier>().NotifyAsync(draft, people, cancellationToken));
            }
        }
    }

    /// <inheritdoc />
    public async Task MarkReadAsync(Guid userId, Guid entityId, CancellationToken cancellationToken)
    {
        try
        {
            var moment = timeProvider.GetUtcNow();
            var here = organization.Current;
            var changed = here is not null && await MarkReadInAsync(Db, userId, entityId, moment, cancellationToken);
            if (!changed && await across.GetHomeAsync(userId, cancellationToken) is { } home && home.Id != here?.Id)
            {
                await across.RunInAsync(home, async services => changed = await MarkReadInAsync(services.GetRequiredService<OrganizationDbContext>(), userId, entityId, moment, cancellationToken));
            }

            if (changed)
            {
                var counts = await across.ReadEachAsync(userId, other => other.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, cancellationToken), cancellationToken);
                events.Changed(userId, counts.Sum(static c => c.Value));
            }
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException)
        {
            // Read twice at once (two pages): the other request marked them.
            if (organization.Current is not null)
            {
                Db.DiscardChanges();
            }

            LogMarkReadFailed(logger, entityId, exception);
        }
    }

    /// <summary>
    /// Logs notifications that could not be marked read.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="entityId">What they concern.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "Notifications about {EntityId} were not marked read")]
    private static partial void LogMarkReadFailed(ILogger logger, Guid entityId, Exception exception);

    /// <summary>
    /// Marks a user's unread notifications about something read in one organization's database.
    /// </summary>
    /// <param name="target">The organization's database.</param>
    /// <param name="userId">The user.</param>
    /// <param name="entityId">What they concern.</param>
    /// <param name="moment">When.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether any was marked.</returns>
    private static async Task<bool> MarkReadInAsync(OrganizationDbContext target, Guid userId, Guid entityId, DateTimeOffset moment, CancellationToken cancellationToken)
    {
        var unread = await target.Notifications.Where(n => n.UserId == userId && n.EntityId == entityId && n.ReadAt == null).ToListAsync(cancellationToken);
        if (unread.Count == 0)
        {
            return false;
        }

        unread.ForEach(n => n.MarkRead(moment));
        await target.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Sends saved notifications to the pages of their recipients with their unread counts in all their organizations
    /// (the badge shows that total).
    /// </summary>
    /// <param name="ids">The notifications.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when handed over.</returns>
    private async Task PublishAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        var owners = await Db.Notifications
            .AsNoTracking()
            .Where(n => ids.Contains(n.Id))
            .Select(static n => new { n.Id, n.UserId })
            .ToDictionaryAsync(static n => n.Id, static n => n.UserId, cancellationToken);
        var unread = new Dictionary<Guid, int>();
        foreach (var user in owners.Values.Distinct())
        {
            var counts = await across.ReadEachAsync(user, other => other.Notifications.CountAsync(n => n.UserId == user && n.ReadAt == null, cancellationToken), cancellationToken);
            unread[user] = counts.Sum(static c => c.Value);
        }

        var here = organization.Require();
        var notifications = (await Db.Notifications.AsNoTracking().Where(n => ids.Contains(n.Id)).Select(NotificationRows.Dto).ToListAsync(cancellationToken))
            .Select(n => NotificationRows.In(n, here));
        foreach (var notification in notifications)
        {
            var user = owners[notification.Id];
            events.Received(user, notification, unread.GetValueOrDefault(user));
        }
    }
}
