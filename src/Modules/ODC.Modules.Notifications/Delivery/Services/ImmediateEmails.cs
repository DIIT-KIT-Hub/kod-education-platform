using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Options;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Queues the immediate e-mails within the limits per item and per hour. The e-mail and its row of
/// <see cref="SentNotificationEmail"/> are written by one save of the master, under a lock of the recipient: two servers never
/// pass a limit together, and a delivery done again finds the row.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="emails">The queue of e-mails.</param>
/// <param name="composer">Composes the e-mails.</param>
/// <param name="options">The limits.</param>
/// <param name="time">The clock.</param>
internal sealed class ImmediateEmails(
    MasterDbContext master,
    IEmailOutbox emails,
    NotificationEmailComposer composer,
    IOptions<NotificationEmailOptions> options,
    TimeProvider time)
{
    /// <summary>
    /// Queues the e-mail about a notification.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="recipient">The recipient.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    public async Task<DeliveryOutcome> QueueAsync(DeliverableNotification notification, DeliveryRecipient recipient, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(recipient);
        if (!NotificationEmailComposer.Reaches(recipient))
        {
            return DeliveryOutcome.Skipped;
        }

        var row = new SentNotificationEmail(KeyOf(notification, recipient.UserId), recipient.UserId, notification.EntityId, time.GetUtcNow());
        var message = composer.Compose(notification, recipient);
        var again = false;
        try
        {
            return await ModelRules.InTransactionAsync(
                master,
                ct =>
                {
                    if (again)
                    {
                        Discard(row);
                    }

                    again = true;
                    return QueueAsync(row, message, ct);
                },
                cancellationToken);
        }
        catch
        {
            Discard(row);
            throw;
        }
    }

    /// <summary>
    /// The key of a delivery: the same notification for the same person through e-mail is always the same row. It is made of the
    /// notification and not of the outbox message behind it: a second delivery of that message makes no second notification, and
    /// a notification that repeats changes its message.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="userId">The recipient.</param>
    /// <returns>The key (a UUID of version 8).</returns>
    internal static Guid KeyOf(DeliverableNotification notification, Guid userId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"odc.notification-email|{notification.Id:N}|{userId:N}|{notification.Kind}")));
        var bytes = hash.AsSpan(0, 16).ToArray();
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>
    /// Decides and queues inside the transaction (run again as a whole after a broken connection).
    /// </summary>
    /// <param name="row">The record of the e-mail.</param>
    /// <param name="message">The e-mail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    private async Task<DeliveryOutcome> QueueAsync(SentNotificationEmail row, EmailMessage message, CancellationToken cancellationToken)
    {
        var key = $"odc.notification-emails:{row.UserId:N}";
        await master.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        if (await master.SentNotificationEmails.AsNoTracking().AnyAsync(e => e.Id == row.Id, cancellationToken))
        {
            return DeliveryOutcome.Sent;
        }

        var limits = options.Value;
        var hour = row.QueuedAt.AddHours(-1);
        var item = row.QueuedAt - limits.ItemInterval;
        if (await master.SentNotificationEmails.AnyAsync(e => e.UserId == row.UserId && e.QueuedAt > item && e.EntityId == row.EntityId, cancellationToken)
            || await master.SentNotificationEmails.CountAsync(e => e.UserId == row.UserId && e.QueuedAt > hour, cancellationToken) >= limits.MaxPerHour)
        {
            return DeliveryOutcome.Deferred;
        }

        emails.Enqueue(message);
        master.SentNotificationEmails.Add(row);
        await master.SaveChangesAsync(cancellationToken);
        return DeliveryOutcome.Sent;
    }

    /// <summary>
    /// Takes back what an attempt added.
    /// </summary>
    /// <param name="row">The record of the e-mail.</param>
    private void Discard(SentNotificationEmail row)
    {
        emails.Discard();
        master.Entry(row).State = EntityState.Detached;
    }
}
