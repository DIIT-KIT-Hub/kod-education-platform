using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Options;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Sends the daily digests that are due (scoped): one e-mail per person with what is still unread in all their organizations.
/// Nothing is sent when nothing is unread or nothing came since the last digest. What a digest could not show — a notification
/// whose own e-mail still waits, or one of an organization that did not answer — stays new for the next one (review R4-E05).
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="across">Reads the organizations of the people.</param>
/// <param name="accounts">The accounts with their preferences.</param>
/// <param name="emails">The queue of e-mails.</param>
/// <param name="composer">Composes the e-mails.</param>
/// <param name="options">The limits.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class NotificationDigests(
    MasterDbContext master,
    IAcrossOrganizations across,
    DeliveryRecipients accounts,
    IEmailOutbox emails,
    NotificationEmailComposer composer,
    IOptions<NotificationEmailOptions> options,
    TimeProvider time,
    ILogger<NotificationDigests> logger)
{
    /// <summary>
    /// How many accounts are claimed at once.
    /// </summary>
    internal const int PageSize = 50;

    /// <summary>
    /// For how many hours a digest waits for an organization that does not answer (tried again with every
    /// <see cref="Lease"/>); then it goes without that organization, so one that is down for long silences nobody.
    /// </summary>
    internal const int SilenceHours = 2;

    /// <summary>
    /// How long a claim lasts: another server takes over what a crash left.
    /// </summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);

    /// <summary>
    /// What counts as new in the first digest of a person.
    /// </summary>
    internal static readonly TimeSpan FirstPeriod = TimeSpan.FromDays(1);

    /// <summary>
    /// Sends the due digests, a page of accounts after another.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were sent.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var sent = 0;
        while (emails.IsEnabled)
        {
            var now = time.GetUtcNow();
            var local = TimeZoneInfo.ConvertTime(now, KyivTime.Zone);
            var claimed = await ClaimAsync(now, DateOnly.FromDateTime(local.DateTime), local.Hour, cancellationToken);
            sent += await SendAsync(claimed, now, local, cancellationToken);
            if (claimed.Count < PageSize)
            {
                break;
            }
        }

        return sent;
    }

    /// <summary>
    /// Whether a digest tells of a notification.
    /// </summary>
    /// <param name="mode">What the person chose for its category.</param>
    /// <param name="delivery">What became of its immediate e-mail, or <see langword="null"/> without one.</param>
    /// <returns>True for one of a digest category that was not e-mailed, and for an immediate one put off.</returns>
    internal static bool Lists(DeliveryMode mode, DeliveryState? delivery) => mode switch
    {
        DeliveryMode.Digest => delivery != DeliveryState.Sent,
        DeliveryMode.Immediately => delivery == DeliveryState.Deferred,
        _ => false,
    };

    /// <summary>
    /// What the digest of a person tells of.
    /// </summary>
    /// <param name="recipient">The person.</param>
    /// <param name="unread">The unread notifications of the page of people, by organization.</param>
    /// <returns>Their notifications, the newest first.</returns>
    private static List<DeliverableNotification> ListFor(DeliveryRecipient recipient, List<Gathered<List<DigestRow>>> unread)
    {
        if (!NotificationEmailComposer.Reaches(recipient))
        {
            return [];
        }

        return
        [
            .. unread
                .SelectMany(o => o.Value
                    .Where(n => n.UserId == recipient.UserId && Lists(recipient.Preferences.ModeOf(NotificationChannel.Email, NotificationCategories.Of(n.Kind)), n.Delivery))
                    .Select(n => new DeliverableNotification(n.Id, n.Kind, n.EntityId, n.Subject, n.Link, n.Count, n.CreatedAt, o.Organization, n.Code)))
                .OrderByDescending(static n => n.CreatedAt),
        ];
    }

    /// <summary>
    /// The oldest unread notification of a person whose own e-mail still waits: the digest does not show it, but it may be put
    /// off to the next one yet.
    /// </summary>
    /// <param name="recipient">The person.</param>
    /// <param name="unread">The unread notifications of the page of people, by organization.</param>
    /// <returns>Its moment, or <see langword="null"/> when none waits.</returns>
    private static DateTimeOffset? FindWaiting(DeliveryRecipient recipient, List<Gathered<List<DigestRow>>> unread)
        => unread
            .SelectMany(static o => o.Value)
            .Where(n => n.UserId == recipient.UserId && n.Delivery == DeliveryState.Waiting
                && recipient.Preferences.ModeOf(NotificationChannel.Email, NotificationCategories.Of(n.Kind)) == DeliveryMode.Immediately)
            .Min(static n => (DateTimeOffset?)n.CreatedAt);

    /// <summary>
    /// Reads the unread notifications of people in one organization.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="people">The people who work or take part there.</param>
    /// <param name="oldest">How old they may be.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The notifications.</returns>
    private static Task<List<DigestRow>> ReadUnreadAsync(OrganizationDbContext db, IReadOnlyList<Guid> people, DateTimeOffset oldest, CancellationToken cancellationToken)
    {
        // An expression tree cannot read the context's extension property.
        var deliveries = db.NotificationDeliveries;
        return db.Notifications
            .AsNoTracking()
            .Where(n => people.Contains(n.UserId) && n.ReadAt == null && n.CreatedAt >= oldest)
            .Select(n => new DigestRow(
                n.Id,
                n.UserId,
                n.Kind,
                n.EntityId,
                n.Subject,
                n.Link,
                n.Count,
                n.CreatedAt,
                deliveries.Where(d => d.NotificationId == n.Id && d.Channel == NotificationChannel.Email).Select(static d => (DeliveryState?)d.State).FirstOrDefault(),
                n.Code))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Logs a digest that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The digest of {UserId} could not be queued; it is tried again")]
    private static partial void LogFailed(ILogger logger, Guid userId, Exception exception);

    /// <summary>
    /// Claims accounts whose digest of the day is due and was not done: those that may get e-mails and whose hour has come. An
    /// account without settings has the defaults. Of two servers only one gets an account: the second one's insertion waits
    /// for the first and then finds the claim.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <param name="today">The day in Kyiv.</param>
    /// <param name="hour">The hour in Kyiv.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The digests, tracked.</returns>
    private async Task<List<NotificationDigest>> ClaimAsync(DateTimeOffset now, DateOnly today, int hour, CancellationToken cancellationToken)
    {
        var leased = now + Lease;
        return await master.NotificationDigests.FromSql($"WITH due AS MATERIALIZED (SELECT u.id FROM users AS u LEFT JOIN notification_settings AS s ON s.user_id = u.id LEFT JOIN notification_digests AS p ON p.user_id = u.id WHERE u.is_active AND u.email_confirmed AND COALESCE(s.email_enabled, TRUE) AND COALESCE(s.digest_hour, {DeliveryPreferences.DefaultDigestHour}) <= {hour} AND (p.last_run_on IS NULL OR p.last_run_on < {today}) AND (p.claimed_until IS NULL OR p.claimed_until <= {now}) ORDER BY u.id LIMIT {PageSize}) INSERT INTO notification_digests AS d (user_id, claimed_until) SELECT id, {leased} FROM due ON CONFLICT (user_id) DO UPDATE SET claimed_until = EXCLUDED.claimed_until WHERE (d.last_run_on IS NULL OR d.last_run_on < {today}) AND (d.claimed_until IS NULL OR d.claimed_until <= {now}) RETURNING d.*")
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Sends the claimed digests: one read per organization for the whole page, then a save per person, which holds the
    /// e-mail and the end of the claim together.
    /// </summary>
    /// <param name="claimed">The digests.</param>
    /// <param name="now">The moment the notifications are read.</param>
    /// <param name="local">The same moment in Kyiv.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were sent.</returns>
    private async Task<int> SendAsync(List<NotificationDigest> claimed, DateTimeOffset now, DateTimeOffset local, CancellationToken cancellationToken)
    {
        if (claimed.Count == 0)
        {
            return 0;
        }

        var limits = options.Value;
        var today = DateOnly.FromDateTime(local.DateTime);
        var ids = claimed.ConvertAll(static d => d.UserId);
        var people = await accounts.ReadAsync(ids, cancellationToken);
        var oldest = now.AddDays(-limits.DigestDays);
        var unread = await across.ReadForEachAsync(ids, (db, here) => ReadUnreadAsync(db, here, oldest, cancellationToken), cancellationToken);
        var places = await across.GetWorkplacesOfAsync(ids, cancellationToken);
        var answered = unread.Select(static o => o.Organization.Id).ToHashSet();
        var sent = 0;
        foreach (var digest in claimed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var recipient = people.GetValueOrDefault(digest.UserId);
            var isSilent = places.TryGetValue(digest.UserId, out var mine) && mine.Any(o => !answered.Contains(o.Id));
            if (isSilent && recipient is not null && local.Hour < Math.Min(recipient.Preferences.DigestHour + SilenceHours, 23))
            {
                // One of their organizations did not answer: the claim runs out and the digest is tried again.
                master.Entry(digest).State = EntityState.Detached;
                continue;
            }

            var listed = recipient is null ? [] : ListFor(recipient, unread);
            var since = digest.LastDigestAt ?? now - FirstPeriod;

            // While an organization stays silent the moment kept does not move, and what was shown yesterday would be new again
            // every day (review R4-F03).
            var fresh = isSilent && since < now - FirstPeriod ? now - FirstPeriod : since;
            var send = listed.Exists(n => n.CreatedAt > fresh);

            // What this digest does not show stays newer than the moment kept.
            var waiting = recipient is null ? null : FindWaiting(recipient, unread);
            DateTimeOffset?[] told = [send ? now : null, waiting?.AddMicroseconds(-1), isSilent ? since : null];
            try
            {
                if (send && recipient is not null)
                {
                    emails.Enqueue(composer.ComposeDigest(listed, recipient, limits.DigestLines));
                }

                digest.Finish(today, told.Min());
                await master.SaveChangesAsync(cancellationToken);
                sent += send ? 1 : 0;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Tried again once the claim runs out, or done by the server that took it over.
                emails.Discard();
                LogFailed(logger, digest.UserId, exception);
            }

            master.Entry(digest).State = EntityState.Detached;
        }

        return sent;
    }
}
