using ODC.Modules.Documents.Documents.Verification.Options;

namespace ODC.Modules.Documents.Documents.Verification.Services;

/// <summary>
/// The names of the rate limit policies of the public verification.
/// </summary>
internal static class VerificationRateLimitPolicies
{
    /// <summary>
    /// The anonymous questions: at most <see cref="VerificationRateLimitOptions.DocumentVerifications"/> per client in ten
    /// minutes.
    /// </summary>
    public const string DocumentVerifications = "document-verifications";

    /// <summary>
    /// The codes created and revoked: at most <see cref="VerificationRateLimitOptions.DocumentVerificationCodes"/> per
    /// person in an hour.
    /// </summary>
    public const string DocumentVerificationCodes = "document-verification-codes";
}
