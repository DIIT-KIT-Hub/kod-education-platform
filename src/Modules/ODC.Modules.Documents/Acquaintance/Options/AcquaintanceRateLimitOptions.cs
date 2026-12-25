using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Acquaintance.Options;

/// <summary>
/// The rate limit of the rounds of acquaintance, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class AcquaintanceRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person starts, extends, reminds of or closes a round (each time up to 2000
    /// people are told).
    /// </summary>
    [Range(1, 1_000)]
    public int DocumentAcquaintance { get; set; } = 30;
}
