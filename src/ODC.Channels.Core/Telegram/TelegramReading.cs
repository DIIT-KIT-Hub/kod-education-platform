namespace ODC.Channels.Core.Telegram;

/// <summary>
/// The end of a wait for the commands of the bot.
/// </summary>
/// <param name="Updates">The updates, or <see langword="null"/> when Telegram did not give them.</param>
/// <param name="Status">The status of its answer, 0 without one.</param>
/// <param name="RetryAfter">How long it asked to wait, if it did.</param>
public sealed record TelegramReading(IReadOnlyList<TelegramUpdate>? Updates, int Status, TimeSpan? RetryAfter = null);
