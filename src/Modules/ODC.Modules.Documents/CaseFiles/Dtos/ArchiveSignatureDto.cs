using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// A signature in the inventory of the archive package.
/// </summary>
/// <param name="SignerName">Who signed.</param>
/// <param name="ActedFor">In whose place, if in another's.</param>
/// <param name="SignedAt">The moment of the signature.</param>
/// <param name="Level">The level of the signature.</param>
/// <param name="Check">What established that it is valid when it was received.</param>
/// <param name="SignedFileSha256">The digest of the signed file.</param>
internal sealed record ArchiveSignatureDto(string SignerName, string? ActedFor, DateTimeOffset SignedAt, string? Level, SignatureCheck Check, string SignedFileSha256);
