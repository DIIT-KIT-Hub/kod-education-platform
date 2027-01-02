namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Remembers whether Telegram knows the token of the bot: its answer 401 means the token was taken back, which only the
/// operator can put right, while every other failure is Telegram's own and passes. In the memory of the process that reads the
/// commands of the bot, which asks Telegram at least every few minutes, so what is remembered is never old.
/// </summary>
/// <param name="time">The clock.</param>
internal sealed class BotTokenState(TimeProvider time)
{
    /// <summary>
    /// How long a refusal counts without another one: longer than the longest pause between two readings of the commands.
    /// </summary>
    internal static readonly TimeSpan Remembered = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The moment of the last refusal in ticks of UTC, 0 when Telegram took the token since.
    /// </summary>
    private long _refusedAt;

    /// <summary>
    /// Gets a value indicating whether Telegram refused the token lately and has not taken it since.
    /// </summary>
    public bool IsRefused => Interlocked.Read(ref _refusedAt) is var at and > 0 && time.GetUtcNow().UtcTicks - at < Remembered.Ticks;

    /// <summary>
    /// Notes an answer of Telegram, or of the gateway about it.
    /// </summary>
    /// <param name="isRefused">Whether the token was refused; <see langword="false"/> for an answer that shows it is known.</param>
    public void Note(bool isRefused) => Interlocked.Exchange(ref _refusedAt, isRefused ? time.GetUtcNow().UtcTicks : 0);
}
