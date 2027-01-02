namespace ODC.Channels.Core.Telegram;

/// <summary>
/// The author of a message. Of what Telegram tells of them only the language is read.
/// </summary>
/// <param name="LanguageCode">The language of their Telegram.</param>
public sealed record TelegramSender(string? LanguageCode);
