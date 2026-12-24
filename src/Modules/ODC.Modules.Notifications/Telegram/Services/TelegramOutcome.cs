namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// How Telegram answered a message of the bot.
/// </summary>
internal enum TelegramOutcome
{
    /// <summary>It took the message.</summary>
    Taken = 0,

    /// <summary>The person blocked the bot or deleted the account.</summary>
    Blocked = 1,

    /// <summary>It refused the message.</summary>
    Refused = 2,

    /// <summary>It did not answer in time, is down or asked to wait.</summary>
    Unavailable = 3,
}
