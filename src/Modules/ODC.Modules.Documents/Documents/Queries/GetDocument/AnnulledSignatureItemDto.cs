using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A signature that no longer counts because the document changed after it was made.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="UserId">The signer's user identifier.</param>
/// <param name="UserName">The signer's full name in the cabinet.</param>
/// <param name="Format">The signature format.</param>
/// <param name="Level">The signature level.</param>
/// <param name="Certificate">The certificate data.</param>
/// <param name="SignedAt">The signing time.</param>
/// <param name="Check">Who verified the signature when it was received.</param>
/// <param name="SignedFileName">The name of the document file it was made on.</param>
/// <param name="Reason">Why it no longer counts.</param>
/// <param name="AnnulledAt">When it stopped counting.</param>
/// <param name="ActedFor">The absent participant in whose place the signer signed.</param>
/// <param name="IsExternal">Whether the signer has no account and signed by an invitation.</param>
/// <param name="Kind">Whether it is the person's signature or the seal of the organization they put.</param>
/// <param name="OrganizationCode">The code (ЄДРПОУ) of the organization in the certificate of the seal.</param>
/// <param name="OrganizationName">The organization's name in the certificate of the seal.</param>
public sealed record AnnulledSignatureItemDto(
    Guid Id,
    Guid UserId,
    string UserName,
    SignatureFormat Format,
    string? Level,
    SignerCertificateDto Certificate,
    DateTimeOffset SignedAt,
    SignatureCheck Check,
    string SignedFileName,
    AnnulmentReason Reason,
    DateTimeOffset AnnulledAt,
    string? ActedFor,
    bool IsExternal,
    SignatureKind Kind = SignatureKind.Signature,
    string? OrganizationCode = null,
    string? OrganizationName = null);
