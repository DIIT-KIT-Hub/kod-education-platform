namespace ODC.Channels.Core.Telegram;

/// <summary>
/// The end of a message of the bot.
/// </summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Status">The status of Telegram's last answer, 0 without one.</param>
/// <param name="RetryAfter">How long Telegram asked to wait, if it did.</param>
/// <param name="IsWithoutButton">Whether Telegram refused the message with its button, so it went once more without it.</param>
public sealed record TelegramSending(TelegramOutcome Outcome, int Status, TimeSpan? RetryAfter = null, bool IsWithoutButton = false);
