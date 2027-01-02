namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Who checked a signature cryptographically when it was received. No member is zero, so a value nobody set (the
/// default) never reads as verified.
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

    /// <summary>
    /// The server, with the trust in the certificate's issuer and in the time-stamping services taken from the trusted lists
    /// of the EU: the signature matches the document's bytes and the signer's key (ECDSA or RSA with SHA-2, by .NET), and the
    /// validation tool EU DSS concluded by those lists that it is a qualified electronic signature. The Ukrainian trust list
    /// was not asked: it does not know the issuer.
    /// </summary>
    European = 3,
}
