using System.Collections.Concurrent;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// How often the bot answers one chat: anybody can write to it, and a stranger who writes without end is not answered without
/// end. In the memory of the server that reads the commands; of a bounded size.
/// </summary>
/// <param name="time">The clock.</param>
internal sealed class TelegramReplyLimiter(TimeProvider time)
{
    /// <summary>
    /// The shortest time between two answers to one chat.
    /// </summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How many chats are remembered at most.
    /// </summary>
    private const int Capacity = 10_000;

    /// <summary>
    /// When each chat was answered last.
    /// </summary>
    private readonly ConcurrentDictionary<long, DateTimeOffset> _answered = new();

    /// <summary>
    /// Whether a chat may be answered now; when it may, the answer is counted.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <returns>The result.</returns>
    public bool TryAnswer(long chatId)
    {
        var now = time.GetUtcNow();
        if (_answered.TryGetValue(chatId, out var last) && now - last < Interval)
        {
            return false;
        }

        if (_answered.Count >= Capacity)
        {
            foreach (var (chat, moment) in _answered)
            {
                if (now - moment >= Interval)
                {
                    _answered.TryRemove(chat, out _);
                }
            }

            if (_answered.Count >= Capacity)
            {
                return false;
            }
        }

        _answered[chatId] = now;
        return true;
    }
}
