using ODC.Modules.Documents.Letterheads.Options;

namespace ODC.Modules.Documents.Letterheads.Services;

/// <summary>
/// The names of the rate limit policies of the letterheads.
/// </summary>
internal static class LetterheadRateLimitPolicies
{
    /// <summary>
    /// The changes: at most <see cref="LetterheadRateLimitOptions.Letterheads"/> per person in an hour.
    /// </summary>
    public const string Letterheads = "letterheads";

    /// <summary>
    /// The samples: at most <see cref="LetterheadRateLimitOptions.LetterheadPreviews"/> per person in a minute.
    /// </summary>
    public const string LetterheadPreviews = "letterhead-previews";
}
