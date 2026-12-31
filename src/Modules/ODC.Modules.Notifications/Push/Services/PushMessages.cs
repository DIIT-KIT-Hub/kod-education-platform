using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Modules.Notifications.Push.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// Sends a message to every browser of a person and keeps what the push services answered: a browser that is gone is
/// forgotten at once, one that keeps failing after <see cref="PushSubscription.MaxFailures"/> failures in a row.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="client">Sends a message.</param>
/// <param name="messages">The limits of the messages.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class PushMessages(MasterDbContext master, PushClient client, ChannelMessages messages, IAuditLogger audit, TimeProvider time)
{
    /// <summary>
    /// How often a failure of a browser is counted.
    /// </summary>
    internal static readonly TimeSpan FailureInterval = TimeSpan.FromHours(1);

    /// <summary>
    /// Sends a notification to the browsers of its recipient.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="recipient">The recipient.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<DeliveryOutcome> DeliverAsync(DeliverableNotification notification, DeliveryRecipient recipient, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(recipient);
        if (!recipient.IsActive)
        {
            return DeliveryOutcome.Skipped;
        }

        var reservation = await messages.ReserveAsync(NotificationChannel.Push, notification, recipient.UserId, cancellationToken);
        if (reservation != ChannelReservation.Granted)
        {
            return reservation == ChannelReservation.AlreadySent ? DeliveryOutcome.Sent : DeliveryOutcome.Skipped;
        }

        IReadOnlyList<PushOutcome> outcomes;
        try
        {
            outcomes = await SendAsync(recipient.UserId, PushPayload.Of(notification, recipient.Language, KyivTime.DateOf(time.GetUtcNow())), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Review R4-E06: a failure nobody foresaw (a key that cannot be decrypted) left the record, and the next attempt
            // took the message for sent. A browser that did take it replaces it by its tag when it comes again.
            await messages.ReleaseAsync(NotificationChannel.Push, notification.Id, recipient.UserId);
            throw;
        }

        if (outcomes.Contains(PushOutcome.Taken))
        {
            return DeliveryOutcome.Sent;
        }

        await messages.ReleaseAsync(NotificationChannel.Push, notification.Id, recipient.UserId);
        return outcomes.Contains(PushOutcome.Unavailable) ? DeliveryOutcome.Retry : DeliveryOutcome.Skipped;
    }

    /// <summary>
    /// Sends a message to every browser of a person.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="payload">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome of every browser.</returns>
    public async Task<IReadOnlyList<PushOutcome>> SendAsync(Guid userId, PushPayload payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var devices = await master.PushSubscriptions.AsNoTracking().Where(s => s.UserId == userId).OrderBy(static s => s.CreatedAt).ToListAsync(cancellationToken);
        var bytes = payload.ToBytes();
        var topic = TopicOf(payload.Tag);

        // Together: a browser of a push service that is slow does not keep the others waiting.
        var outcomes = await Task.WhenAll(devices.Select(device => client.SendAsync(device, bytes, topic, cancellationToken)));
        foreach (var (device, outcome) in devices.Zip(outcomes))
        {
            // What a push service answered is kept even when the request that asked is gone meanwhile.
            await RecordAsync(device, outcome);
        }

        return outcomes;
    }

    /// <summary>
    /// The topic of a tag: 32 characters of base64url, the most a push service takes.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The topic, which tells the push service nothing.</returns>
    internal static string TopicOf(string tag) => Base64Url.EncodeToString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(tag)))[..32];

    /// <summary>
    /// Keeps the outcome of a browser.
    /// </summary>
    /// <param name="device">The browser.</param>
    /// <param name="outcome">The outcome.</param>
    /// <returns>A task.</returns>
    private async Task RecordAsync(PushSubscription device, PushOutcome outcome)
    {
        var now = time.GetUtcNow();
        var row = master.PushSubscriptions.Where(s => s.Id == device.Id);
        if (outcome == PushOutcome.Taken)
        {
            await row.ExecuteUpdateAsync(
                set => set.SetProperty(static s => s.LastSuccessAt, now).SetProperty(static s => s.Failures, 0).SetProperty(static s => s.FailedAt, (DateTimeOffset?)null),
                CancellationToken.None);
            return;
        }

        if (outcome != PushOutcome.Gone)
        {
            var counted = now - FailureInterval;
            await row.Where(s => s.FailedAt == null || s.FailedAt <= counted).ExecuteUpdateAsync(
                set => set.SetProperty(static s => s.Failures, static s => s.Failures + 1).SetProperty(static s => s.FailedAt, now),
                CancellationToken.None);
            if (!await row.AnyAsync(static s => s.Failures >= PushSubscription.MaxFailures, CancellationToken.None))
            {
                return;
            }
        }

        await ForgetAsync(device.Id, outcome == PushOutcome.Gone ? "підписки більше немає у службі сповіщень" : "служба сповіщень не приймає повідомлень");
    }

    /// <summary>
    /// Removes a browser with its audit entry.
    /// </summary>
    /// <param name="id">The browser.</param>
    /// <param name="reason">Why.</param>
    /// <returns>A task.</returns>
    private async Task ForgetAsync(Guid id, string reason)
    {
        if (await master.PushSubscriptions.FirstOrDefaultAsync(s => s.Id == id, CancellationToken.None) is not { } device)
        {
            return;
        }

        var details = $"Вимкнено сповіщення у браузері {device.Browser}: {reason}";
        audit.Add(AuditActions.PushUnsubscribed, nameof(PushSubscription), device.Id.ToString(), details, AuditTrail.Platform);
        master.PushSubscriptions.Remove(device);
        try
        {
            await master.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Its owner removed it meanwhile.
            audit.Discard();
            master.DiscardChanges();
        }
    }
}
