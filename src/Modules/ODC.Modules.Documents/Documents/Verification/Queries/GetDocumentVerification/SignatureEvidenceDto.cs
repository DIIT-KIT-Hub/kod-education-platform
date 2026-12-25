using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Verification.Dtos;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;

/// <summary>
/// What the cabinet keeps of a signature and of its check.
/// </summary>
/// <param name="Id">The signature.</param>
/// <param name="UserId">The signer's account.</param>
/// <param name="UserName">The signer's name in the cabinet.</param>
/// <param name="Format">The format.</param>
/// <param name="Packaging">Whether the file is inside the signature.</param>
/// <param name="Level">The level the server found in the signature.</param>
/// <param name="Certificate">The certificate it was made with.</param>
/// <param name="SignedAt">The signing time.</param>
/// <param name="TimeSource">Where the signing time came from.</param>
/// <param name="ReceivedAt">The moment the server received (and verified) it; not kept for an annulled signature.</param>
/// <param name="Check">Who verified it when it was received.</param>
/// <param name="SignedFileSha256">The SHA-256 of the file it was made on.</param>
/// <param name="AnnulmentReason">Why it no longer counts, for an annulled one.</param>
/// <param name="AnnulledAt">When it was annulled.</param>
/// <param name="ActedFor">The absent participant in whose place the signer signed, with a key of their own.</param>
/// <param name="Kind">Whether it is the person's signature or the seal of the organization they put.</param>
/// <param name="OrganizationCode">The code (ЄДРПОУ) of the organization in the certificate of the seal.</param>
/// <param name="OrganizationName">The organization's name in the certificate of the seal.</param>
public sealed record SignatureEvidenceDto(
    Guid Id,
    Guid UserId,
    string UserName,
    SignatureFormat Format,
    SignaturePackaging Packaging,
    string? Level,
    SignerCertificateDto Certificate,
    DateTimeOffset SignedAt,
    SigningTimeSource TimeSource,
    DateTimeOffset? ReceivedAt,
    SignatureCheck Check,
    string SignedFileSha256,
    AnnulmentReason? AnnulmentReason,
    DateTimeOffset? AnnulledAt,
    string? ActedFor,
    SignatureKind Kind = SignatureKind.Signature,
    string? OrganizationCode = null,
    string? OrganizationName = null);
