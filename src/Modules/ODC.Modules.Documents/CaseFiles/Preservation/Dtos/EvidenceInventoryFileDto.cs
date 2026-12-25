using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Dtos;

/// <summary>
/// A file an evidence record covers. It names no person: who signed is in the signature itself.
/// </summary>
/// <param name="Kind">What the file is.</param>
/// <param name="DocumentId">The document it belongs to.</param>
/// <param name="DocumentNumber">The registration number of the document.</param>
/// <param name="Sha256">The SHA-256 of the file.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Signature">What the cabinet established about the signature, of a signature's file.</param>
internal sealed record EvidenceInventoryFileDto(EvidenceObjectKind Kind, Guid DocumentId, string? DocumentNumber, string Sha256, long Size, EvidenceInventorySignatureDto? Signature);
