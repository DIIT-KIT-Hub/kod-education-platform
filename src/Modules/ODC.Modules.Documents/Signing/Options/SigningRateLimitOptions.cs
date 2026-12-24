using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// The rate limits of the signing relay and of the taxpayer numbers, in the section every rate limit shares
/// (<c>RateLimits</c>).
/// </summary>
public sealed class SigningRateLimitOptions
{
    /// <summary>
    /// Gets or sets the requests to the signing relay (OCSP, TSP, CMP) per person in a minute: a signature sends up to
    /// eight, so the fifty documents signed one after another in one window fit.
    /// </summary>
    [Range(1, 100_000)]
    public int EuSignProxy { get; set; } = 480;

    /// <summary>
    /// Gets or sets the confirmations of a taxpayer number (a signature of the cabinet's challenge, verified on the
    /// server) per person in an hour: the client confirms once before the first signature, so a few suffice.
    /// </summary>
    [Range(1, 10_000)]
    public int TaxNumberConfirmations { get; set; } = 20;
}
