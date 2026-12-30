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

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Holds the messages of the channels other than e-mail to the limits of the e-mails, each channel by itself, and to one
/// message per notification. A message is recorded before it leaves, in a transaction of its own under a lock of the person,
/// and the record is taken back when the other side did not take it or the sending failed in any other way: nothing waits for another server inside a transaction,
/// and a server that stops in between tells nobody twice (at worst the cabinet alone tells of that notification).
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="options">The limits.</param>
/// <param name="time">The clock.</param>
internal sealed class ChannelMessages(MasterDbContext master, IOptions<NotificationEmailOptions> options, TimeProvider time)
{
    /// <summary>
    /// Records a message that is about to leave.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="notification">The notification.</param>
    /// <param name="userId">The recipient.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it may leave.</returns>
    public Task<ChannelReservation> ReserveAsync(NotificationChannel channel, DeliverableNotification notification, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        var id = KeyOf(channel, notification.Id, userId);
        return ModelRules.InTransactionAsync(master, ct => ReserveAsync(id, channel, notification.EntityId, userId, ct), cancellationToken);
    }

    /// <summary>
    /// Takes the record of a message back that did not leave; never cancelled, or the next attempt would take it for sent.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="notificationId">The notification.</param>
    /// <param name="userId">The recipient.</param>
    /// <returns>How many records were deleted.</returns>
    public Task<int> ReleaseAsync(NotificationChannel channel, Guid notificationId, Guid userId)
    {
        var id = KeyOf(channel, notificationId, userId);
        return master.SentChannelMessages.Where(m => m.Id == id).ExecuteDeleteAsync(CancellationToken.None);
    }

    /// <summary>
    /// The key of a message: the same notification for the same person through the same channel is always the same row.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="notificationId">The notification.</param>
    /// <param name="userId">The recipient.</param>
    /// <returns>The key (a UUID of version 8).</returns>
    internal static Guid KeyOf(NotificationChannel channel, Guid notificationId, Guid userId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"odc.notification-message|{channel}|{notificationId:N}|{userId:N}")));
        var bytes = hash.AsSpan(0, 16).ToArray();
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>
    /// Decides and records inside the transaction (run again as a whole after a broken connection).
    /// </summary>
    /// <param name="id">The key of the message.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="entityId">What the notification concerns.</param>
    /// <param name="userId">The recipient.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it may leave.</returns>
    private async Task<ChannelReservation> ReserveAsync(Guid id, NotificationChannel channel, Guid entityId, Guid userId, CancellationToken cancellationToken)
    {
        var key = $"odc.notification-messages:{userId:N}";
        await master.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        if (await master.SentChannelMessages.AnyAsync(m => m.Id == id, cancellationToken))
        {
            return ChannelReservation.AlreadySent;
        }

        var limits = options.Value;
        var now = time.GetUtcNow();
        var hour = now.AddHours(-1);
        var item = now - limits.ItemInterval;
        var mine = master.SentChannelMessages.Where(m => m.UserId == userId && m.Channel == channel);
        if (await mine.AnyAsync(m => m.SentAt > item && m.EntityId == entityId, cancellationToken)
            || await mine.CountAsync(m => m.SentAt > hour, cancellationToken) >= limits.MaxPerHour)
        {
            return ChannelReservation.TooMany;
        }

        // Written at once and not through the change tracker, which may hold what the channel changes itself.
        var name = channel.ToString();
        await master.Database.ExecuteSqlAsync($"INSERT INTO notification_messages (id, user_id, channel, entity_id, sent_at) VALUES ({id}, {userId}, {name}, {entityId}, {now})", cancellationToken);
        return ChannelReservation.Granted;
    }
}
