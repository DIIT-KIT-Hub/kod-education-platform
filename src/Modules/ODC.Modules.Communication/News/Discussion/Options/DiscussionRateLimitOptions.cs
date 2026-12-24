using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Communication.News.Discussion.Options;

/// <summary>
/// The rate limits of the discussions under the news, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class DiscussionRateLimitOptions
{
    /// <summary>
    /// Gets or sets the comments and replies under the news, written and edited, per person in a minute (audit RATE-05).
    /// </summary>
    [Range(1, 10_000)]
    public int NewsComments { get; set; } = 10;

    /// <summary>
    /// Gets or sets the comments and replies under the news, written and edited, per person in a day.
    /// </summary>
    [Range(1, 100_000)]
    public int NewsCommentsPerDay { get; set; } = 200;

    /// <summary>
    /// Gets or sets the reactions to the news and their comments per person in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int NewsReactions { get; set; } = 60;
}
