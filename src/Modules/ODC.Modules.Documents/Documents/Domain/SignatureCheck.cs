namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Who checked a signature cryptographically when it was received. No member is zero, so a value nobody set (the
/// default) never reads as verified (review R3-N05).
/// </summary>
public enum SignatureCheck
{
    /// <summary>
    /// The server: the signature matches the document's bytes and the signer's key, and the qualified certificate
    /// chains to a CA of the trust list and was in force — ECDSA or RSA with SHA-2 by .NET, the national algorithms
    /// (ДСТУ 4145, ГОСТ 34.311, ДСТУ 7564) by the provider's (IIT) library installed on the server.
    /// </summary>
    Server = 1,

    /// <summary>
    /// Not verified by the server: a signature an earlier version accepted with the check of the signer's browser
    /// only (a development mode that no longer exists). No new signature gets it — the server refuses what it cannot
    /// verify —, and the card shows it as not verified.
    /// </summary>
    Library = 2,
}
