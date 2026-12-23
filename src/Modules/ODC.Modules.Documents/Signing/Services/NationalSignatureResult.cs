namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The outcome of a server-side verification of a signature of the national algorithms.
/// </summary>
internal enum NationalSignatureResult
{
    /// <summary>
    /// The signature matches the document and the signer's key; the certificate chains to a CA of the trust list and
    /// is in force (its status was asked of the CA when revocation is checked).
    /// </summary>
    Verified,

    /// <summary>
    /// The signature does not match the document or the certificate's key.
    /// </summary>
    Invalid,

    /// <summary>
    /// The certificate does not chain to a CA of the trust list, or it was not in force at the signing time.
    /// </summary>
    Untrusted,

    /// <summary>
    /// The certificate was revoked or blocked.
    /// </summary>
    Revoked,

    /// <summary>
    /// The certificate's status could not be learned from the CA.
    /// </summary>
    RevocationUnknown,

    /// <summary>
    /// The verifier is not installed or failed: the signature is neither accepted as verified nor refused.
    /// </summary>
    Unavailable,
}
