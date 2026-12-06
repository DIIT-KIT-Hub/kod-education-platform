using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Verifies a signature file a signer's browser made for a document before the server accepts it: the file belongs to
/// this document (and, in a cumulative format, is the previous version plus exactly one signature), the new signature
/// matches the document and the signer's key, the certificate is a qualified signing certificate of a CA of the trust
/// list, in force at the signing time, and names the signer. The certificate data and the signing time come from the
/// signature only, never from the browser's report.
/// </summary>
public interface ISignatureVerifier
{
    /// <summary>
    /// Verifies a new signature.
    /// </summary>
    /// <param name="evidence">The document, the signature file and what it must satisfy.</param>
    /// <returns>The signer's certificate, the signing time and who checked it; or the refusal.</returns>
    Result<VerifiedSignature> Verify(SignatureEvidence evidence);
}
