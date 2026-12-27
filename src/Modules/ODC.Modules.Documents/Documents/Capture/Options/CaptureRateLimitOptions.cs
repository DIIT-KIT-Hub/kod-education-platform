using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Capture.Options;

/// <summary>
/// The rate limit of the reading of files for proposals, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class CaptureRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many files an hour one person has read; one at a time, whatever the number.
    /// </summary>
    [Range(1, 100_000)]
    public int DocumentCaptures { get; set; } = 300;
}
