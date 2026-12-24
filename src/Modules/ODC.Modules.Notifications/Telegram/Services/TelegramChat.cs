namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// A chat with the bot.
/// </summary>
/// <param name="Id">Its number.</param>
/// <param name="Type">Its kind: <c>private</c> for one with a single person.</param>
internal sealed record TelegramChat(long Id, string? Type);
