namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The outcome of a certificate check against the trust list.
/// </summary>
internal enum CertificateTrustResult
{
    /// <summary>
    /// The chain reaches a trusted CA and nothing in it was revoked (or revocation was not asked).
    /// </summary>
    Trusted = 0,

    /// <summary>
    /// The chain does not reach a trusted CA (a self-signed or foreign certificate), or a certificate in it was not valid.
    /// </summary>
    Untrusted = 1,

    /// <summary>
    /// A certificate of the chain was revoked.
    /// </summary>
    Revoked = 2,

    /// <summary>
    /// Whether a certificate was revoked could not be learned (the CA's server did not answer).
    /// </summary>
    RevocationUnknown = 3,
}
