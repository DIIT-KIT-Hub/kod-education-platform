using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A collected signature.
/// </summary>
/// <param name="Id">The signature identifier.</param>
/// <param name="UserId">The signer's user identifier; of a person without an account their place on the route.</param>
/// <param name="UserName">The signer's full name in the cabinet, or the one in the certificate of a person without an account.</param>
/// <param name="Format">The signature format.</param>
/// <param name="Packaging">The packaging.</param>
/// <param name="Level">The signature level.</param>
/// <param name="KeyMedia">The key storage type.</param>
/// <param name="Certificate">The certificate data.</param>
/// <param name="SignedAt">The signing time.</param>
/// <param name="FileName">The signature file name.</param>
/// <param name="Size">The signature file size.</param>
/// <param name="Check">Who verified the signature when it was received: the server, or only the signer's browser.</param>
/// <param name="ActedFor">The absent participant in whose place the signer signed, with a key of their own.</param>
/// <param name="IsExternal">Whether the signer has no account and signed by an invitation.</param>
/// <param name="Kind">Whether it is the person's signature or the seal of the organization they put.</param>
/// <param name="OrganizationCode">The code (ЄДРПОУ) of the organization in the certificate of the seal.</param>
/// <param name="OrganizationName">The organization's name in the certificate of the seal.</param>
public sealed record DocumentSignatureItemDto(
    Guid Id,
    Guid UserId,
    string UserName,
    SignatureFormat Format,
    SignaturePackaging Packaging,
    string? Level,
    KeyMediaType KeyMedia,
    SignerCertificateDto Certificate,
    DateTimeOffset SignedAt,
    string FileName,
    long Size,
    SignatureCheck Check,
    string? ActedFor,
    bool IsExternal,
    SignatureKind Kind = SignatureKind.Signature,
    string? OrganizationCode = null,
    string? OrganizationName = null);
