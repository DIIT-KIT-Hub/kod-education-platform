namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The object identifiers several readers of signatures and certificates share; one only a single type reads is that
/// type's own.
/// </summary>
internal static class Oids
{
    /// <summary>
    /// The content type of CMS SignedData (RFC 5652).
    /// </summary>
    public const string SignedData = "1.2.840.113549.1.7.2";

    /// <summary>
    /// The signature time-stamp attribute (an RFC 3161 token over the signature value; CAdES-T and above).
    /// </summary>
    public const string SignatureTimeStamp = "1.2.840.113549.1.9.16.2.14";

    /// <summary>
    /// The authority information access extension (OCSP and CA issuers addresses).
    /// </summary>
    public const string AuthorityInformationAccess = "1.3.6.1.5.5.7.1.1";

    /// <summary>
    /// The X.520 organizationName attribute.
    /// </summary>
    public const string OrganizationName = "2.5.4.10";

    /// <summary>
    /// The digest SHA-256.
    /// </summary>
    public const string Sha256 = "2.16.840.1.101.3.4.2.1";

    /// <summary>
    /// The digest SHA-384.
    /// </summary>
    public const string Sha384 = "2.16.840.1.101.3.4.2.2";

    /// <summary>
    /// The digest SHA-512.
    /// </summary>
    public const string Sha512 = "2.16.840.1.101.3.4.2.3";

    /// <summary>
    /// The digest ГОСТ 34.311.
    /// </summary>
    public const string Gost34311 = "1.2.804.2.1.1.1.1.2.1";

    /// <summary>
    /// The digest ДСТУ 7564 («Купина») of 256 bits.
    /// </summary>
    public const string Kupyna256 = "1.2.804.2.1.1.1.1.2.2.1";

    /// <summary>
    /// The digest ДСТУ 7564 of 384 bits.
    /// </summary>
    public const string Kupyna384 = "1.2.804.2.1.1.1.1.2.2.2";

    /// <summary>
    /// The digest ДСТУ 7564 of 512 bits.
    /// </summary>
    public const string Kupyna512 = "1.2.804.2.1.1.1.1.2.2.3";
}
