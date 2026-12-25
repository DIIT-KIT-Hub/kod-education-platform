using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Import.Dtos;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;

/// <summary>
/// The verification protocol of a document.
/// </summary>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="File">The registered file.</param>
/// <param name="Signatures">The signatures that count, the earliest first.</param>
/// <param name="AnnulledSignatures">The annulled signatures, the latest annulled first.</param>
/// <param name="PreparedAt">The moment the protocol was read.</param>
/// <param name="Annexes">The annexes the user sees, in their order.</param>
/// <param name="MainDocumentNumber">The registration number of the document this one is an annex of, if it is one.</param>
/// <param name="International">Whether the route is for recipients in the EU.</param>
/// <param name="ImportedSignatures">What the last check found in the signatures of a document signed outside the cabinet; <see langword="null"/> for a
/// document made here.</param>
/// <param name="AnnulledAt">Since when the document is annulled by agreement of its parties.</param>
/// <param name="AnnulmentActNumber">The registration number of the act that annuls it.</param>
public sealed record DocumentVerificationDto(
    string? RegistrationNumber,
    string Title,
    DocumentFileInfoDto File,
    IReadOnlyList<SignatureEvidenceDto> Signatures,
    IReadOnlyList<SignatureEvidenceDto> AnnulledSignatures,
    DateTimeOffset PreparedAt,
    IReadOnlyList<VerificationAnnexDto> Annexes,
    string? MainDocumentNumber,
    bool International = false,
    IReadOnlyList<ImportedSignatureDto>? ImportedSignatures = null,
    DateTimeOffset? AnnulledAt = null,
    string? AnnulmentActNumber = null);
