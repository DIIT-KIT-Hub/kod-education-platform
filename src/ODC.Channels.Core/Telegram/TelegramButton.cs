namespace ODC.Channels.Core.Telegram;

/// <summary>
/// The button under a message.
/// </summary>
/// <param name="Text">What is written on it.</param>
/// <param name="Url">The address it opens.</param>
public sealed record TelegramButton(string Text, string Url);
