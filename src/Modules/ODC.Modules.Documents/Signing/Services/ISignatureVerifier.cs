using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Verifies a signature file a signer's browser made for a document before the server accepts it: the file belongs to
/// this document (and, in a cumulative format, is the previous version plus exactly one signature), the new signature
/// matches the document and the signer's key, the certificate is a qualified signing certificate of a CA of the trust
/// list, in force at the signing time, and names the signer. The certificate data and the signing time come from the
/// signature only, never from the browser's report.
/// </summary>
internal interface ISignatureVerifier
{
    /// <summary>
    /// Verifies a new signature.
    /// </summary>
    /// <param name="evidence">The document, the signature file and what it must satisfy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signer's certificate, the signing time, who checked it and the signature's level; or the refusal.</returns>
    Task<Result<VerifiedSignature>> VerifyAsync(SignatureEvidence evidence, CancellationToken cancellationToken);
}
