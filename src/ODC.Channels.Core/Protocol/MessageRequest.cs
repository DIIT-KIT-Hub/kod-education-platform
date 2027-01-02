using ODC.Channels.Core.Telegram;

namespace ODC.Channels.Core.Protocol;

/// <summary>
/// Sends a message of a bot.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="Text">The text, plain, at most <see cref="GatewayLimits.MaxMessageText"/> characters.</param>
/// <param name="Button">The button under it, if any.</param>
public sealed record MessageRequest(long ChatId, string Text, TelegramButton? Button = null);
