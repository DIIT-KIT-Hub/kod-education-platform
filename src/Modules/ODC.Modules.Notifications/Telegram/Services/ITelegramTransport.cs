using ODC.Channels.Core.Telegram;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// The way to Telegram: this process itself, or the notification gateway that alone holds the token of the bot. Both tell the
/// same outcomes, leave Telegram alone for a while after a failure and keep a failure that repeats from filling the log.
/// </summary>
internal interface ITelegramTransport
{
    /// <summary>
    /// Waits for the next commands of the bot.
    /// </summary>
    /// <param name="offset">The first update not read yet; Telegram forgets those before it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updates, or <see langword="null"/> when Telegram did not answer.</returns>
    Task<IReadOnlyList<TelegramUpdate>?> ReadUpdatesAsync(long offset, CancellationToken cancellationToken);

    /// <summary>
    /// Sends a message.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="text">The text, plain.</param>
    /// <param name="button">The button under it, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it ended.</returns>
    Task<TelegramOutcome> SendAsync(long chatId, string text, TelegramButton? button, CancellationToken cancellationToken);
}
