using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Letterheads.Options;

/// <summary>
/// The rate limits of the letterheads, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class LetterheadRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person adds, changes or deletes letterheads.
    /// </summary>
    [Range(1, 10_000)]
    public int Letterheads { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many samples one person asks for in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int LetterheadPreviews { get; set; } = 30;
}
