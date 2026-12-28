using System.Collections.Concurrent;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Services;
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
/// Default <see cref="INotifier"/>. Recipients are the organization's members and admitted guests
/// (<see cref="NotificationRecipients"/>); a second delivery of one outbox message notifies nobody twice — the unique
/// index on the message, the person and the kind refuses a concurrent second row, and a collected notification changes
/// only while it still names the message it last counted (its origin is its concurrency token) —, and a failure drops
/// only the notifications this call touched.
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
    /// How often a save that lost a race with another delivery of the same message is done again.
    /// </summary>
    private const int Attempts = 3;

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
        for (var attempt = 1; ; attempt++)
        {
            var touched = new List<Notification>();
            try
            {
                var changed = await SaveAsync(draft, wanted, origin, touched, cancellationToken);
                if (changed.Count > 0)
                {
                    await PublishAsync(changed, cancellationToken);
                }

                return;
            }
            catch (DbUpdateException exception) when (attempt < Attempts && DatabaseErrors.IsRace(exception))
            {
                // Another delivery of the same message notified some of them first: read again, they are left out now.
                Forget(touched);
            }
            catch
            {
                // The outbox tries the message again: what was saved is found by its origin then.
                Forget(touched);
                throw;
            }
        }
    }

    /// <inheritdoc />
    public async Task NotifyWhereTheyWorkAsync(NotificationDraft draft, IReadOnlyCollection<Guid> recipients, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(recipients);
        draft = draft with { OriginId = draft.OriginId ?? delivered.Id };
        var here = organization.Current;
        var people = recipients.Distinct().ToList();
        var homes = await across.GetHomesAsync(people, cancellationToken);
        var groups = new Dictionary<Guid, (Organization Organization, List<Guid> People)>();
        foreach (var recipient in people)
        {
            if ((homes.GetValueOrDefault(recipient) ?? here) is not { } home)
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

        foreach (var (home, group) in groups.Values)
        {
            if (home.Id == here?.Id)
            {
                await NotifyAsync(draft, group, cancellationToken);
            }
            else
            {
                await across.RunInAsync(home, services => services.GetRequiredService<INotifier>().NotifyAsync(draft, group, cancellationToken));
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
            LogMarkReadFailed(logger, entityId, exception);
        }
    }

    /// <inheritdoc />
    public async Task SettleAsync(Guid entityId, NotificationKind kind, IReadOnlyCollection<Guid> concerned, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(concerned);
        var settled = await Db.Notifications
            .Where(n => n.EntityId == entityId && n.Kind == kind && n.ReadAt == null && !concerned.Contains(n.UserId))
            .ToListAsync(cancellationToken);
        var moment = timeProvider.GetUtcNow();
        settled.ForEach(n => n.MarkRead(moment));
        await SaveForOwnersAsync(settled, cancellationToken);
    }

    /// <inheritdoc />
    public async Task ForgetAsync(Guid entityId, CancellationToken cancellationToken)
    {
        if (organization.Current is null)
        {
            await ChangeEverywhereAsync(n => n.EntityId == entityId, static (other, gone) => other.Notifications.RemoveRange(gone), cancellationToken);
            return;
        }

        var gone = await Db.Notifications.Where(n => n.EntityId == entityId).ToListAsync(cancellationToken);
        Db.Notifications.RemoveRange(gone);
        await SaveForOwnersAsync(gone, cancellationToken);
    }

    /// <inheritdoc />
    public async Task ForgetForAsync(Guid person, DateTimeOffset until, CancellationToken cancellationToken)
    {
        // Possibly a year of them, so in batches; the planned deliveries go by their foreign key (ON DELETE CASCADE).
        // What is about the platform (their requests to the support, replies under the news) is no work of the
        // organization: it stays theirs wherever it is kept.
        var platform = NotificationRecipients.PlatformKinds;
        var deleted = await Db.Notifications
            .Where(n => n.UserId == person && n.CreatedAt <= until && !platform.Contains(n.Kind))
            .OrderBy(static n => n.CreatedAt)
            .ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        if (deleted > 0)
        {
            await PublishUnreadAsync([person], cancellationToken);
        }
    }

    /// <inheritdoc />
    public Task EraseContentAsync(Guid sourceId, CancellationToken cancellationToken)
        => RequoteAsync(sourceId, null, null, cancellationToken);

    /// <inheritdoc />
    public async Task RequoteAsync(Guid sourceId, string? preview, IReadOnlyCollection<Guid>? readers, CancellationToken cancellationToken)
    {
        // Only those that quote something else than they should, so a second delivery changes and tells nothing. Whoever
        // may no longer read the source keeps no quotation at all (review R4-D01): the text they were told of is not the
        // message's any more, and its new one is not written for them.
        var quotation = Notification.QuotationOf(preview);
        var everybody = readers is null;
        IReadOnlyCollection<Guid> people = readers ?? [];
        Expression<Func<Notification, bool>> stale;
        if (everybody)
        {
            stale = n => n.SourceId == sourceId && n.Preview != quotation;
        }
        else
        {
            stale = n => n.SourceId == sourceId
                && ((people.Contains(n.UserId) && n.Preview != quotation) || (!people.Contains(n.UserId) && n.Preview != null));
        }

        if (organization.Current is null)
        {
            await ChangeEverywhereAsync(stale, (_, found) => QuoteAnew(found), cancellationToken);
            return;
        }

        var quoting = await Db.Notifications.Where(stale).ToListAsync(cancellationToken);
        QuoteAnew(quoting);
        await SaveForOwnersAsync(quoting, cancellationToken);

        void QuoteAnew(List<Notification> found)
        {
            foreach (var notification in found)
            {
                if (everybody || people.Contains(notification.UserId))
                {
                    notification.Requote(quotation);
                }
                else
                {
                    notification.ErasePreview();
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task EraseForAsync(Guid entityId, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(people);
        var quoting = await Db.Notifications.Where(n => n.EntityId == entityId && people.Contains(n.UserId) && n.Preview != null).ToListAsync(cancellationToken);
        quoting.ForEach(static n => n.ErasePreview());
        await SaveForOwnersAsync(quoting, cancellationToken);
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
        try
        {
            await target.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            unread.ForEach(n => target.Entry(n).State = EntityState.Detached);
            throw;
        }

        return true;
    }

    /// <summary>
    /// Changes the notifications about something of the master database in every active organization and tells the pages
    /// of their owners. An organization that did not answer fails the call, so the outbox tries the message again (the
    /// others have nothing left to change then). A suspended organization is not visited (review R4-D04, a risk that
    /// remains: docs/threat-model.md): the only walk that reaches one, <c>ReadEveryEvenSuspendedAsync</c>, reads as the
    /// owner of its database for a decision and writes nothing — the organization is locked on purpose, a restore may be
    /// replacing its database, and one that cannot be read would make every edit of a comment a dead message. Its
    /// notifications keep what they quoted and are read by nobody until it is resumed.
    /// </summary>
    /// <param name="concerned">Which notifications.</param>
    /// <param name="change">Deletes or changes them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every organization is done.</returns>
    private async Task ChangeEverywhereAsync(Expression<Func<Notification, bool>> concerned, Action<OrganizationDbContext, List<Notification>> change, CancellationToken cancellationToken)
    {
        var owners = new ConcurrentBag<Guid>();
        try
        {
            await across.ReadEveryCompleteAsync(
                async other =>
                {
                    var found = await other.Notifications.Where(concerned).ToListAsync(cancellationToken);
                    change(other, found);
                    await other.SaveChangesAsync(cancellationToken);
                    found.ForEach(n => owners.Add(n.UserId));
                    return found.Count;
                },
                cancellationToken);
        }
        finally
        {
            await PublishUnreadAsync([.. owners.Distinct()], cancellationToken);
        }
    }

    /// <summary>
    /// Saves the notifications of the people who may still be told and were not told by this message yet.
    /// </summary>
    /// <param name="draft">What to tell.</param>
    /// <param name="wanted">The people (without the actor).</param>
    /// <param name="origin">The outbox message, if any.</param>
    /// <param name="touched">Collects every notification added or changed (dropped again on a failure).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The notifications saved.</returns>
    private async Task<List<Guid>> SaveAsync(NotificationDraft draft, List<Guid> wanted, Guid? origin, List<Notification> touched, CancellationToken cancellationToken)
    {
        var active = await Db.Members.Where(u => wanted.Contains(u.Id) && u.IsActive).Select(static u => u.Id).ToListAsync(cancellationToken);
        var users = await services.GetRequiredService<NotificationRecipients>().FindAmongAsync(active, draft.Kind, cancellationToken);
        if (origin is { } message && users.Count > 0)
        {
            // A second delivery of the message (a retry, or the dispatcher after a delivery that lost its inbox row).
            var had = await Db.Notifications.Where(n => n.OriginId == message && n.Kind == draft.Kind && users.Contains(n.UserId)).Select(static n => n.UserId).ToListAsync(cancellationToken);
            users = [.. users.Except(had)];
        }

        if (draft.OnceSince is { } since && users.Count > 0)
        {
            var told = await Db.Notifications
                .Where(n => users.Contains(n.UserId) && n.EntityId == draft.EntityId && n.Kind == draft.Kind && n.CreatedAt >= since)
                .Select(static n => n.UserId)
                .ToListAsync(cancellationToken);
            users = [.. users.Except(told)];
        }

        if (users.Count == 0)
        {
            return [];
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
        var created = new List<Notification>();
        foreach (var user in users)
        {
            if (collected.Find(n => n.UserId == user) is { } existing)
            {
                existing.Repeat(actor, draft.Subject, draft.Preview, moment, origin, draft.SourceId, draft.Link, draft.Code);
                touched.Add(existing);
                changed.Add(existing.Id);
                continue;
            }

            var notification = new Notification(user, draft.Kind, actor, draft.EntityId, draft.Subject, draft.Preview, draft.Code, draft.Link, moment, origin, draft.SourceId);
            Db.Notifications.Add(notification);
            touched.Add(notification);
            created.Add(notification);
            changed.Add(notification.Id);
        }

        // What also goes outside the cabinet is saved with the notifications and delivered in the background; one that only
        // repeats told its person already.
        Db.Set<NotificationDelivery>().AddRange(await services.GetRequiredService<DeliveryPlanner>().PlanAsync(created, draft.DeliverAfter, cancellationToken));
        await Db.SaveChangesAsync(cancellationToken);
        return changed;
    }

    /// <summary>
    /// Drops the notifications a failed call added or changed with their deliveries, and nothing else of the context.
    /// </summary>
    /// <param name="touched">The notifications.</param>
    private void Forget(List<Notification> touched)
    {
        var ids = touched.Select(static n => n.Id).ToHashSet();
        foreach (var delivery in Db.ChangeTracker.Entries<NotificationDelivery>().Where(e => ids.Contains(e.Entity.NotificationId)).ToList())
        {
            delivery.State = EntityState.Detached;
        }

        foreach (var notification in touched)
        {
            Db.Entry(notification).State = EntityState.Detached;
        }
    }

    /// <summary>
    /// Saves notifications of several people that were marked read, changed or deleted and tells their pages the new unread
    /// counts. A failure drops them from the context and is thrown: the outbox tries the message again.
    /// </summary>
    /// <param name="changed">The notifications.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when handed over.</returns>
    private async Task SaveForOwnersAsync(List<Notification> changed, CancellationToken cancellationToken)
    {
        if (changed.Count == 0)
        {
            return;
        }

        var owners = changed.Select(static n => n.UserId).Distinct().ToList();
        try
        {
            await Db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            Forget(changed);
            throw;
        }

        await PublishUnreadAsync(owners, cancellationToken);
    }

    /// <summary>
    /// Tells the pages of people their unread counts after some of their notifications were read or deleted.
    /// </summary>
    /// <param name="owners">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when handed over.</returns>
    private async Task PublishUnreadAsync(List<Guid> owners, CancellationToken cancellationToken)
    {
        if (owners.Count == 0)
        {
            return;
        }

        var counts = await CountUnreadAsync(owners, cancellationToken);
        owners.ForEach(owner => events.Changed(owner, counts(owner)));
    }

    /// <summary>
    /// Counts the unread notifications of people in all their organizations: one read per organization, whatever the
    /// number of people.
    /// </summary>
    /// <param name="users">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The count of a person.</returns>
    private async Task<Func<Guid, int>> CountUnreadAsync(List<Guid> users, CancellationToken cancellationToken)
    {
        var counts = await across.ReadForEachAsync(
            users,
            (other, people) => other.Notifications
                .Where(n => people.Contains(n.UserId) && n.ReadAt == null)
                .GroupBy(static n => n.UserId)
                .Select(static g => new { User = g.Key, Count = g.Count() })
                .ToDictionaryAsync(static g => g.User, static g => g.Count, cancellationToken),
            cancellationToken);
        return user => counts.Sum(c => c.Value.GetValueOrDefault(user));
    }

    /// <summary>
    /// Sends saved notifications to the pages of their recipients with their unread counts in all their organizations
    /// (the badge shows that total): one read per organization of the recipients, whatever their number.
    /// </summary>
    /// <param name="ids">The notifications.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when handed over.</returns>
    private async Task PublishAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        var here = organization.Require();
        var owners = await Db.Notifications
            .AsNoTracking()
            .Where(n => ids.Contains(n.Id))
            .Select(static n => new { n.Id, n.UserId })
            .ToDictionaryAsync(static n => n.Id, static n => n.UserId, cancellationToken);
        var notifications = (await Db.Notifications.AsNoTracking().Where(n => ids.Contains(n.Id)).Select(NotificationRows.Dto).ToListAsync(cancellationToken))
            .Select(n => (UserId: owners[n.Id], Dto: NotificationRows.In(n, here)))
            .ToList();
        var counts = await CountUnreadAsync([.. owners.Values.Distinct()], cancellationToken);
        foreach (var (user, notification) in notifications)
        {
            events.Received(user, notification, counts(user));
        }
    }
}
