namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// What Telegram tells the bot of: here only a message somebody sent it.
/// </summary>
/// <param name="UpdateId">Its number.</param>
/// <param name="Message">The message.</param>
internal sealed record TelegramUpdate(long UpdateId, TelegramMessage? Message);
