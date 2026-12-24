using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Notifications.Telegram.Domain;

/// <summary>
/// How far the commands sent to the bot are read, and which server reads them now (master database): Telegram gives them to
/// one reader at a time. The reading is a lease, renewed by every request and free again once it runs out.
/// </summary>
[AuditIgnore]
public sealed class TelegramBot
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TelegramBot"/> class.
    /// </summary>
    /// <param name="botId">The number of the bot.</param>
    /// <param name="nextUpdateId">The first update not read yet.</param>
    /// <param name="readBy">The server that reads.</param>
    /// <param name="readUntil">The end of its lease.</param>
    public TelegramBot(long botId, long nextUpdateId, Guid readBy, DateTimeOffset readUntil)
    {
        BotId = botId;
        NextUpdateId = nextUpdateId;
        ReadBy = readBy;
        ReadUntil = readUntil;
    }

    /// <summary>
    /// Gets the number of the bot: the public part of its token.
    /// </summary>
    public long BotId { get; private set; }

    /// <summary>
    /// Gets the first update not read yet.
    /// </summary>
    public long NextUpdateId { get; private set; }

    /// <summary>
    /// Gets the server that reads (an identifier of its process).
    /// </summary>
    public Guid ReadBy { get; private set; }

    /// <summary>
    /// Gets the end of its lease.
    /// </summary>
    public DateTimeOffset ReadUntil { get; private set; }
}
