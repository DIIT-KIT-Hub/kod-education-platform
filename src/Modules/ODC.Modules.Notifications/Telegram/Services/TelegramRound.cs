namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// How a round of reading the bot's commands ended.
/// </summary>
internal enum TelegramRound
{
    /// <summary>The commands were read; the next round follows at once.</summary>
    Done = 0,

    /// <summary>Another server reads them.</summary>
    NotMine = 1,

    /// <summary>Telegram did not answer.</summary>
    Failed = 2,
}
