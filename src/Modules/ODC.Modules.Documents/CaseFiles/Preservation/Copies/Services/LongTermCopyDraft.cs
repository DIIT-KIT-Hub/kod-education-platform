using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// What came of the work on one copy, before it is saved.
/// </summary>
/// <param name="Version">The stored new version, or <see langword="null"/>.</param>
/// <param name="MadeOf">The version of the copy it was made of, or <see langword="null"/> for the original.</param>
/// <param name="SourceSha256">The SHA-256 of the file it was made of.</param>
/// <param name="Stamping">Its time-stamp; of several, the one whose authority's certificate ends first, by which the copy is renewed.</param>
/// <param name="Failure">Why there is no new version.</param>
/// <param name="IsAuthorityAtFault">Whether the authority failed, so the next files would fail as well.</param>
internal sealed record LongTermCopyDraft(
    LongTermCopyVersion? Version,
    LongTermCopyVersion? MadeOf,
    string SourceSha256,
    LongTermStamping? Stamping,
    LongTermCopyFailure? Failure,
    bool IsAuthorityAtFault)
{
    /// <summary>
    /// Gets every time-stamp the version got, each to be recorded and counted.
    /// </summary>
    public IReadOnlyList<LongTermStamping> Stampings { get; init; } = Stamping is null ? [] : [Stamping];

    /// <summary>
    /// Gets a value indicating whether the stored copy was found damaged.
    /// </summary>
    public bool IsCopyDamaged { get; init; }

    /// <summary>
    /// A failed attempt.
    /// </summary>
    /// <param name="failure">The reason.</param>
    /// <param name="isAuthorityAtFault">Whether the authority failed.</param>
    /// <returns>The outcome.</returns>
    public static LongTermCopyDraft Failed(LongTermCopyFailure failure, bool isAuthorityAtFault = false) => new(null, null, string.Empty, null, failure, isAuthorityAtFault);
}
