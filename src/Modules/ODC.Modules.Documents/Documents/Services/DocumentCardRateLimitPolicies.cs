using ODC.Modules.Documents.Documents.Options;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The names of the rate limit policies of the document card.
/// </summary>
internal static class DocumentCardRateLimitPolicies
{
    /// <summary>
    /// The comments written, edited and deleted: at most <see cref="DocumentCardRateLimitOptions.DocumentComments"/> per
    /// person in a minute and <see cref="DocumentCardRateLimitOptions.DocumentCommentsPerHour"/> in an hour.
    /// </summary>
    public const string DocumentComments = "document-comments";

    /// <summary>
    /// The views recorded: at most <see cref="DocumentCardRateLimitOptions.DocumentViews"/> per person in a minute.
    /// </summary>
    public const string DocumentViews = "document-views";
}
