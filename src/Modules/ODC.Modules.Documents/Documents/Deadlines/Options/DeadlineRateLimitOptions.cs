using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Deadlines.Options;

/// <summary>
/// The rate limit of moving deadlines, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class DeadlineRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person moves deadlines (each time the participants are told).
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentDeadlines { get; set; } = 30;
}
