using ODC.Modules.Documents.Documents.Capture.Options;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The names of the rate limit policies of the reading of files.
/// </summary>
internal static class CaptureRateLimitPolicies
{
    /// <summary>
    /// The files read: at most <see cref="CaptureRateLimitOptions.DocumentCaptures"/> per person in an hour.
    /// </summary>
    public const string Captures = "document-captures";
}
