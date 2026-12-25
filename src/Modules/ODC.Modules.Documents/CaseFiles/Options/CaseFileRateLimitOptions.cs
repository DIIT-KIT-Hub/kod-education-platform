using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.CaseFiles.Options;

/// <summary>
/// The rate limits of the cases, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class CaseFileRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person changes the nomenclature, closes or hands over cases and places or
    /// lifts legal holds.
    /// </summary>
    [Range(1, 10_000)]
    public int CaseFiles { get; set; } = 300;

    /// <summary>
    /// Gets or sets how many documents an hour one person files into cases.
    /// </summary>
    [Range(1, 100_000)]
    public int DocumentFilings { get; set; } = 1200;

    /// <summary>
    /// Gets or sets how many times an hour one person prepares, approves, refuses, cancels or carries out acts of destruction.
    /// </summary>
    [Range(1, 1_000)]
    public int DestructionActs { get; set; } = 60;
}
