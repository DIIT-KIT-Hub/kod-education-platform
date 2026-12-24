namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// A message to the bot.
/// </summary>
/// <param name="Chat">The chat.</param>
/// <param name="From">Who wrote it.</param>
/// <param name="Text">The text, if it has one.</param>
internal sealed record TelegramMessage(TelegramChat? Chat, TelegramSender? From, string? Text);
