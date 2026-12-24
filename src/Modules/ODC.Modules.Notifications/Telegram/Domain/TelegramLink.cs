using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Notifications.Telegram.Domain;

/// <summary>
/// The Telegram chat a person linked to their account (master database): one chat per account, one account per chat.
/// </summary>
public sealed class TelegramLink
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TelegramLink"/> class.
    /// </summary>
    /// <param name="userId">The account (a <see cref="User"/>).</param>
    /// <param name="chatId">The private chat with the bot.</param>
    /// <param name="linkedAt">When.</param>
    public TelegramLink(Guid userId, long chatId, DateTimeOffset linkedAt)
    {
        UserId = userId;
        ChatId = chatId;
        LinkedAt = linkedAt;
    }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the chat: in Telegram it identifies the person, so the audit trail only says that it changed.
    /// </summary>
    [AuditMask]
    public long ChatId { get; private set; }

    /// <summary>
    /// Gets when it was linked.
    /// </summary>
    public DateTimeOffset LinkedAt { get; private set; }

    /// <summary>
    /// Replaces the chat with another one of the same person.
    /// </summary>
    /// <param name="chatId">The new chat.</param>
    /// <param name="now">The current moment.</param>
    public void MoveTo(long chatId, DateTimeOffset now)
    {
        ChatId = chatId;
        LinkedAt = now;
    }
}
