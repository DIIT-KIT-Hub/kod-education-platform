using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Appeals.Options;

/// <summary>
/// The rate limits of the citizens' appeals, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class AppealRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person registers or changes appeals, their topics and the days nobody works.
    /// </summary>
    [Range(1, 10_000)]
    public int Appeals { get; set; } = 240;

    /// <summary>
    /// Gets or sets how many times a minute one person searches the appeals.
    /// </summary>
    [Range(1, 10_000)]
    public int AppealSearches { get; set; } = 120;
}
