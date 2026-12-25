using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Contracts.Options;

/// <summary>
/// The rate limit of changing contracts, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class ContractRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person sets, changes or closes the terms of contracts.
    /// </summary>
    [Range(1, 10_000)]
    public int ContractChanges { get; set; } = 120;
}
