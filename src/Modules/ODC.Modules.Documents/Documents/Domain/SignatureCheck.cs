namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Who checked a signature cryptographically when it was received.
/// </summary>
public enum SignatureCheck
{
    /// <summary>
    /// The server: the signature matches the document's bytes and the signer's key, and the qualified certificate
    /// chains to a CA of the trust list and was in force — ECDSA or RSA with SHA-2 by .NET, the national algorithms
    /// (ДСТУ 4145, ГОСТ 34.311, ДСТУ 7564) by the provider's (IIT) library installed on the server.
    /// </summary>
    Server = 0,

    /// <summary>
    /// Only the signing library of the trust service provider (IIT) in the signer's browser: a signature the server
    /// could not verify (XAdES, a national algorithm while the server has no IIT library), accepted only where the
    /// settings allow it (<c>Signing:Iit:Required</c> off). The server checked the certificate's data, usage,
    /// qualification, owner and validity and that the file belongs to this document.
    /// </summary>
    Library = 1,
}
