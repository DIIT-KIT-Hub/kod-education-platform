using ODC.Modules.Documents.Documents.Deadlines.Options;

namespace ODC.Modules.Documents.Documents.Deadlines.Services;

/// <summary>
/// The names of the rate limit policies of the deadlines.
/// </summary>
internal static class DeadlineRateLimitPolicies
{
    /// <summary>
    /// The deadlines moved: at most <see cref="DeadlineRateLimitOptions.DocumentDeadlines"/> per person in an hour.
    /// </summary>
    public const string DocumentDeadlines = "document-deadlines";
}
