using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.GetLongTermCopies;

/// <summary>
/// The long-term copy of a signature file, or why the attempts to make it failed. The original never changes.
/// </summary>
/// <param name="SignatureId">The signature.</param>
/// <param name="Format">Its format.</param>
/// <param name="OriginalSha256">The SHA-256 of the original.</param>
/// <param name="Sha256">The SHA-256 of the copy, or <see langword="null"/> while there is none.</param>
/// <param name="Size">The size of the copy in bytes.</param>
/// <param name="StampCount">How many archive time-stamps it holds.</param>
/// <param name="LastStampedAt">The time of the newest one.</param>
/// <param name="Authority">Its authority.</param>
/// <param name="VerifiableUntil">The end of the authority's certificate: the copy is to be renewed before it.</param>
/// <param name="RenewAt">When it will be renewed.</param>
/// <param name="Failure">Why the last attempt failed, or <see langword="null"/> (also for a guest).</param>
/// <param name="FailedAt">When it failed.</param>
/// <param name="IsDamaged">Whether the stored copy was found damaged and waits to be made again.</param>
public sealed record LongTermCopyDto(
    Guid SignatureId,
    SignatureFormat Format,
    string OriginalSha256,
    string? Sha256,
    long? Size,
    int StampCount,
    DateTimeOffset? LastStampedAt,
    string? Authority,
    DateTimeOffset? VerifiableUntil,
    DateTimeOffset? RenewAt,
    LongTermCopyFailure? Failure,
    DateTimeOffset? FailedAt,
    bool IsDamaged)
{
    /// <summary>
    /// Gets a value indicating whether the copy can be downloaded.
    /// </summary>
    public bool IsAvailable => Sha256 is not null && !IsDamaged;
}
