using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// What came of extending a file.
/// </summary>
/// <param name="Content">The new version, or <see langword="null"/>.</param>
/// <param name="Stamp">Its time-stamp; of several, the one whose authority's certificate ends first.</param>
/// <param name="Failure">Why there is no new version, or <see langword="null"/>.</param>
internal sealed record LongTermCopyOutcome(byte[]? Content, TimeStampAnswer? Stamp, LongTermCopyFailure? Failure)
{
    /// <summary>
    /// Gets every time-stamp the new version got: one of each signer where every signature has its own.
    /// </summary>
    public IReadOnlyList<TimeStampAnswer> Stamps { get; init; } = Stamp is null ? [] : [Stamp];

    /// <summary>
    /// Nothing was made.
    /// </summary>
    /// <param name="failure">The reason.</param>
    /// <returns>The outcome.</returns>
    public static LongTermCopyOutcome Refused(LongTermCopyFailure failure) => new(null, null, failure);
}
