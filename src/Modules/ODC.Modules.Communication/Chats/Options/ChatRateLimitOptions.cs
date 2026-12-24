using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Communication.Chats.Options;

/// <summary>
/// The rate limits of the chats, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class ChatRateLimitOptions
{
    /// <summary>
    /// Gets or sets the messages to chats (a forward and an edit count as one each) per person in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int ChatMessages { get; set; } = 60;

    /// <summary>
    /// Gets or sets the group chats a person creates in an hour (review R4-C04).
    /// </summary>
    [Range(1, 10_000)]
    public int ChatGroups { get; set; } = 20;

    /// <summary>
    /// Gets or sets the group chats a person creates in a day.
    /// </summary>
    [Range(1, 100_000)]
    public int ChatGroupsPerDay { get; set; } = 60;

    /// <summary>
    /// Gets or sets the changes of chats per person in a minute: a one-to-one chat opened, members added or removed, a
    /// group renamed.
    /// </summary>
    [Range(1, 10_000)]
    public int ChatChanges { get; set; } = 30;

    /// <summary>
    /// Gets or sets the reactions to messages of chats per person in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int ChatReactions { get; set; } = 60;
}
