using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// A long-term copy in the archive package of a case.
/// </summary>
/// <param name="File">The name of its entry.</param>
/// <param name="Format">The format of the signature.</param>
/// <param name="OriginalSha256">The SHA-256 of the signature file it was made of.</param>
/// <param name="Sha256">The SHA-256 of the copy.</param>
/// <param name="StampCount">How many archive time-stamps it holds.</param>
/// <param name="Stamps">The time-stamps the cabinet put.</param>
internal sealed record ArchiveLongTermCopyDto(
    string File,
    SignatureFormat Format,
    string OriginalSha256,
    string Sha256,
    int StampCount,
    IReadOnlyList<ArchiveLongTermStampDto> Stamps);
