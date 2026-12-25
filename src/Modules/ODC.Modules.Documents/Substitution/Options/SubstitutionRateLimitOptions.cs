using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Substitution.Options;

/// <summary>
/// The rate limits of the absences, the groups of signers and the replacement of an executor, in the section every rate
/// limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class SubstitutionRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person records or ends absences.
    /// </summary>
    [Range(1, 10_000)]
    public int MemberAbsences { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many times an hour one person changes the groups of signers.
    /// </summary>
    [Range(1, 10_000)]
    public int SignerGroups { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many times an hour one person replaces an executor (each time up to 500 documents change).
    /// </summary>
    [Range(1, 1_000)]
    public int DocumentReassignments { get; set; } = 20;
}
