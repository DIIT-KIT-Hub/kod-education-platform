using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Counterparties.Options;

/// <summary>
/// The rate limits of the directory of counterparties, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class CounterpartyRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person adds, changes or deletes counterparties.
    /// </summary>
    [Range(1, 10_000)]
    public int Counterparties { get; set; } = 120;

    /// <summary>
    /// Gets or sets how many times an hour one person imports counterparties (a trial run counts).
    /// </summary>
    [Range(1, 10_000)]
    public int CounterpartyImports { get; set; } = 20;
}
