using ODC.Modules.Documents.Documents.Dtos;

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
public sealed record DocumentVerificationDto(
    string RegistrationNumber,
    string Title,
    DocumentFileInfoDto File,
    IReadOnlyList<SignatureEvidenceDto> Signatures,
    IReadOnlyList<SignatureEvidenceDto> AnnulledSignatures,
    DateTimeOffset PreparedAt);
