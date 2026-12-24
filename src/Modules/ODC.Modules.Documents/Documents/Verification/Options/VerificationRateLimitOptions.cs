using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Verification.Options;

/// <summary>
/// The rate limits of the public verification, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class VerificationRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times in ten minutes one client (an address, an IPv6 one by its /64) asks about documents by
    /// their public codes.
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentVerifications { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many times an hour one person creates or revokes public codes.
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentVerificationCodes { get; set; } = 60;
}
