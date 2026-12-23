using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Communication.Chats.Options;

/// <summary>
/// The rate limits of the chats, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class ChatRateLimitOptions
{
    /// <summary>
    /// Gets or sets the messages to chats (a forward counts as one) per person in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int ChatMessages { get; set; } = 60;
}
