namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// The author of a message. Of what Telegram tells of them only the language is read.
/// </summary>
/// <param name="LanguageCode">The language of their Telegram.</param>
internal sealed record TelegramSender(string? LanguageCode);
