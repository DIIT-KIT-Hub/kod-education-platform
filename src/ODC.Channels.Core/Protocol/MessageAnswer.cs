using ODC.Channels.Core.Telegram;

namespace ODC.Channels.Core.Protocol;

/// <summary>
/// How a message of a bot ended.
/// </summary>
/// <param name="Outcome">What the messenger made of it.</param>
/// <param name="RetryAfterSeconds">How long the messenger asked to wait, if it did.</param>
public sealed record MessageAnswer(TelegramOutcome Outcome, int? RetryAfterSeconds = null);
