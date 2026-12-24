namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// What became of a code sent to the bot.
/// </summary>
internal enum TelegramLinking
{
    /// <summary>The chat is linked.</summary>
    Linked = 0,

    /// <summary>The code is unknown, used, too old, or the account changed since.</summary>
    Refused = 1,

    /// <summary>The chat belongs to another account.</summary>
    Taken = 2,
}
