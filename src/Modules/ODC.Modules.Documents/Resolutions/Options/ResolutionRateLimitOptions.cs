using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Resolutions.Options;

/// <summary>
/// The rate limit of the resolutions, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class ResolutionRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person writes or changes resolutions: each change tells up to twenty people.
    /// </summary>
    [Range(1, 10_000)]
    public int Resolutions { get; set; } = 120;
}
