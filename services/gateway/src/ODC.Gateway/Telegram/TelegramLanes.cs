using ODC.Processing.Core.Lanes;

namespace ODC.Gateway.Telegram;

/// <summary>
/// How much is asked of Telegram at once. Nobody waits for a turn: the cabinet has its own pauses.
/// </summary>
/// <param name="concurrentMessages">How many messages are sent at once.</param>
internal sealed class TelegramLanes(int concurrentMessages) : IDisposable
{
    /// <summary>
    /// Gets the one place of whoever waits for the commands: Telegram gives them to one reader.
    /// </summary>
    public WorkLane Updates { get; } = new(1, 0, TimeSpan.Zero);

    /// <summary>
    /// Gets the places of the messages.
    /// </summary>
    public WorkLane Messages { get; } = new(concurrentMessages, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public void Dispose()
    {
        Updates.Dispose();
        Messages.Dispose();
    }
}
