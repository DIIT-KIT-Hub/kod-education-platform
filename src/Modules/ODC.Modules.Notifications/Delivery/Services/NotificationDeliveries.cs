using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Options;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Makes the immediate deliveries of one organization that are due (scoped, the organization entered). Everything is asked
/// again at this moment: whether the notification is still unread, whether the person may still be told of it, and what they
/// want.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="organization">The organization.</param>
/// <param name="recipients">Who may still be told.</param>
/// <param name="accounts">The accounts with their preferences.</param>
/// <param name="channels">The channels.</param>
/// <param name="options">The delay.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class NotificationDeliveries(
    OrganizationDbContext db,
    OrganizationContext organization,
    NotificationRecipients recipients,
    DeliveryRecipients accounts,
    IEnumerable<INotificationChannel> channels,
    IOptions<NotificationEmailOptions> options,
    TimeProvider time,
    ILogger<NotificationDeliveries> logger)
{
    /// <summary>
    /// How many deliveries are claimed at once.
    /// </summary>
    internal const int BatchSize = 100;

    /// <summary>
    /// How long a claim lasts: another server takes over what a crash left.
    /// </summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>
    /// After this long an immediate delivery is none any more (the server or the database was down): the next digest tells of
    /// it. Shorter than <see cref="NotificationDigestService.EmailsKept"/>, so the record of a sent one is still there.
    /// </summary>
    internal static readonly TimeSpan LongestWait = TimeSpan.FromDays(1);

    /// <summary>
    /// Makes the due deliveries.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were sent.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var sent = 0;
        while (true)
        {
            var now = time.GetUtcNow();
            var claimed = await ClaimAsync(now, cancellationToken);
            sent += await DeliverAsync(claimed, now, cancellationToken);
            if (claimed.Count < BatchSize)
            {
                return sent;
            }
        }
    }

    /// <summary>
    /// Logs a delivery that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="notificationId">The notification.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The notification {NotificationId} could not be delivered outside the cabinet; it is tried again")]
    private static partial void LogFailed(ILogger logger, Guid notificationId, Exception exception);

    /// <summary>
    /// Claims a batch of due deliveries for a lease; another server skips them.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deliveries, tracked, the oldest first.</returns>
    private async Task<List<NotificationDelivery>> ClaimAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var due = now - options.Value.Delay;
        var leased = now + Lease;
        var claimed = await db.NotificationDeliveries.FromSql($"WITH batch AS MATERIALIZED (SELECT id FROM notification_deliveries WHERE state = 'Waiting' AND created_at <= {due} AND (claimed_until IS NULL OR claimed_until <= {now}) ORDER BY created_at LIMIT {BatchSize} FOR UPDATE SKIP LOCKED) UPDATE notification_deliveries AS d SET claimed_until = {leased} FROM batch WHERE d.id = batch.id RETURNING d.*")
            .ToListAsync(cancellationToken);
        return [.. claimed.OrderBy(static d => d.CreatedAt).ThenBy(static d => d.Id)];
    }

    /// <summary>
    /// Makes claimed deliveries, one after another: what became of each is saved before the next one.
    /// </summary>
    /// <param name="claimed">The deliveries.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were sent.</returns>
    private async Task<int> DeliverAsync(List<NotificationDelivery> claimed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (claimed.Count == 0)
        {
            return 0;
        }

        var ids = claimed.ConvertAll(static d => d.NotificationId);
        var notifications = await db.Notifications.AsNoTracking().Where(n => ids.Contains(n.Id) && n.ReadAt == null).ToDictionaryAsync(static n => n.Id, cancellationToken);
        var allowed = new HashSet<(Guid UserId, NotificationKind Kind)>();
        foreach (var kind in notifications.Values.GroupBy(static n => n.Kind))
        {
            var people = await recipients.FindAmongAsync([.. kind.Select(static n => n.UserId).Distinct()], kind.Key, cancellationToken);
            allowed.UnionWith(people.Select(person => (person, kind.Key)));
        }

        var found = await accounts.ReadAsync([.. notifications.Values.Select(static n => n.UserId)], cancellationToken);
        var sent = 0;
        foreach (var delivery in claimed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var notification = notifications.GetValueOrDefault(delivery.NotificationId);
            var recipient = notification is not null && allowed.Contains((notification.UserId, notification.Kind)) ? found.GetValueOrDefault(notification.UserId) : null;
            try
            {
                var outcome = await DecideAsync(delivery, notification, recipient, now, cancellationToken);
                if (outcome == DeliveryOutcome.Retry)
                {
                    db.Entry(delivery).State = EntityState.Detached;
                    continue;
                }

                await SettleAsync(delivery, outcome);
                sent += outcome == DeliveryOutcome.Sent ? 1 : 0;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Tried again once the claim runs out, until it is too old.
                db.Entry(delivery).State = EntityState.Detached;
                LogFailed(logger, delivery.NotificationId, exception);
            }
        }

        return sent;
    }

    /// <summary>
    /// Hands a delivery over to its channel, when it still should be.
    /// </summary>
    /// <param name="delivery">The delivery.</param>
    /// <param name="notification">The notification, or <see langword="null"/> when it was read or deleted meanwhile.</param>
    /// <param name="recipient">The recipient, or <see langword="null"/> when they may not be told any more.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What becomes of it.</returns>
    private async Task<DeliveryOutcome> DecideAsync(NotificationDelivery delivery, Notification? notification, DeliveryRecipient? recipient, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var channel = channels.FirstOrDefault(c => c.Channel == delivery.Channel);
        if (notification is null || recipient is null || channel is not { IsEnabled: true }
            || recipient.Preferences.ModeOf(delivery.Channel, NotificationCategories.Of(notification.Kind)) != DeliveryMode.Immediately)
        {
            // A category that became a digest meanwhile is listed there without this row.
            return DeliveryOutcome.Skipped;
        }

        if (now - delivery.CreatedAt > LongestWait)
        {
            // Only the e-mails have a digest that would still tell of it.
            return delivery.Channel == NotificationChannel.Email ? DeliveryOutcome.Deferred : DeliveryOutcome.Skipped;
        }

        var content = new DeliverableNotification(notification.Id, notification.Kind, notification.EntityId, notification.Subject, notification.Link, notification.Count, notification.CreatedAt, organization.Require(), notification.Code);
        return await channel.DeliverAsync(content, recipient, cancellationToken);
    }

    /// <summary>
    /// Records what became of a delivery; never cancelled, since it may be sent already.
    /// </summary>
    /// <param name="delivery">The delivery.</param>
    /// <param name="outcome">What became of it.</param>
    /// <returns>A task.</returns>
    private async Task SettleAsync(NotificationDelivery delivery, DeliveryOutcome outcome)
    {
        if (outcome == DeliveryOutcome.Skipped)
        {
            db.NotificationDeliveries.Remove(delivery);
        }
        else
        {
            delivery.Settle(outcome == DeliveryOutcome.Sent ? DeliveryState.Sent : DeliveryState.Deferred);
        }

        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The notification was deleted meanwhile, and its delivery with it.
            db.Entry(delivery).State = EntityState.Detached;
        }
    }
}
