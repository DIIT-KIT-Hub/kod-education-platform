using ODC.Modules.Documents.Documents.Verification.Dtos;

namespace ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

/// <summary>
/// What the public page tells of a document. Every field here is read by strangers: a new one needs a reason in
/// <c>docs/threat-model.md</c>.
/// </summary>
/// <param name="OrganizationName">The organization the document belongs to.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="RegisteredAt">The moment of registration.</param>
/// <param name="TypeName">The name of the document's type when it is one the cabinet brought; a type an organization made is
/// its own vocabulary and is not named to strangers (<see langword="null"/>).</param>
/// <param name="State">Its state.</param>
/// <param name="FileSha256">The SHA-256 of the registered file.</param>
/// <param name="FileSize">The size of the file in bytes.</param>
/// <param name="Signatures">The signatures that count, the earliest first.</param>
/// <param name="AnnulledSignatures">How many signatures were annulled.</param>
/// <param name="Annexes">The annexes that were sent with the document, in their order.</param>
/// <param name="MainDocumentNumber">The registration number of the document this one is an annex of, if it is one.</param>
/// <param name="IsImported">Whether the document was signed outside the cabinet and brought in: the cabinet vouches only for keeping the
/// file as it came.</param>
/// <param name="ImportedSignatures">What the server found in the signatures of such a document; empty for any other.</param>
/// <param name="AnnulledAt">Since when the document is annulled by agreement of its parties; the reason and the act are not told.</param>
public sealed record VerifiedDocumentDto(
    string OrganizationName,
    string? RegistrationNumber,
    DateTimeOffset RegisteredAt,
    string? TypeName,
    VerifiedDocumentState State,
    string FileSha256,
    long FileSize,
    IReadOnlyList<PublicSignatureDto> Signatures,
    int AnnulledSignatures,
    IReadOnlyList<VerifiedAnnexDto> Annexes,
    string? MainDocumentNumber,
    bool IsImported,
    IReadOnlyList<PublicImportedSignatureDto> ImportedSignatures,
    DateTimeOffset? AnnulledAt);
