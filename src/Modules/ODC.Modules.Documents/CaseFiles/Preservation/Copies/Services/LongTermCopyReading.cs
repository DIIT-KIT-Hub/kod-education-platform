using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// What a builder read from a file.
/// </summary>
/// <param name="Subjects">The certificates whose validation data the file needs.</param>
/// <param name="StampCount">How many archive time-stamps it holds.</param>
/// <param name="Failure">Why it cannot be extended, or <see langword="null"/>.</param>
internal sealed record LongTermCopyReading(IReadOnlyList<LongTermCopySubject> Subjects, int StampCount, LongTermCopyFailure? Failure)
{
    /// <summary>
    /// Gets how many time-stamps the next version takes: one, or one of every signer where each signature has its own.
    /// </summary>
    public int StampsNeeded { get; init; } = 1;

    /// <summary>
    /// Gets what keeps the file verifiable now, among <see cref="Subjects"/>: the authority of the newest time-stamp, or that of
    /// every signer where each signature has its own.
    /// </summary>
    public IReadOnlyList<LongTermCopySubject> NewestStamps { get; init; } = Subjects.Where(static s => s.IsStampAuthority).MaxBy(static s => s.At) is { } newest ? [newest] : [];

    /// <summary>
    /// A file that cannot be extended.
    /// </summary>
    /// <param name="failure">The reason.</param>
    /// <returns>The reading.</returns>
    public static LongTermCopyReading Refused(LongTermCopyFailure failure) => new([], 0, failure);
}
