using ODC.Modules.Communication.News.Discussion.Options;

namespace ODC.Modules.Communication.News.Discussion.Services;

/// <summary>
/// The names of the rate limit policies of the discussions under the news.
/// </summary>
internal static class DiscussionRateLimitPolicies
{
    /// <summary>
    /// The comments and replies under the news: every reply notifies someone, and everyone reads them; an edit
    /// counts like a new one. At most
    /// <see cref="DiscussionRateLimitOptions.NewsComments"/> per person in a minute and
    /// <see cref="DiscussionRateLimitOptions.NewsCommentsPerDay"/> in a day.
    /// </summary>
    public const string NewsComments = "news-comments";

    /// <summary>
    /// The reactions to the news and their comments: at most <see cref="DiscussionRateLimitOptions.NewsReactions"/> per
    /// person in a minute.
    /// </summary>
    public const string NewsReactions = "news-reactions";
}
