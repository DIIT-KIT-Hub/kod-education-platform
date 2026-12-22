using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The signature checks as the tests of their rules call them: one after another, waited for.
/// </summary>
internal static class SignatureChecks
{
    extension(ISignatureVerifier verifier)
    {
        /// <summary>
        /// Verifies a signature and waits for the answer.
        /// </summary>
        /// <param name="evidence">The evidence.</param>
        /// <returns>The verified signature, or the refusal.</returns>
        public Result<VerifiedSignature> Verify(SignatureEvidence evidence)
            => Task.Run(() => verifier.VerifyAsync(evidence, CancellationToken.None)).GetAwaiter().GetResult();
    }

    extension(PdfInspection inspection)
    {
        /// <summary>
        /// Checks the structure of a signed PDF and waits for the answer.
        /// </summary>
        /// <param name="pdf">The file.</param>
        /// <param name="basisLength">The length of the signed version.</param>
        /// <param name="signature">The byte range of the new signature.</param>
        /// <returns>The outcome.</returns>
        public PdfInspected Check(byte[] pdf, int basisLength, PdfByteRange signature)
            => Task.Run(() => inspection.CheckAsync(pdf, basisLength, signature, CancellationToken.None)).GetAwaiter().GetResult();
    }

    /// <summary>
    /// A CAdES signer with SHA-256: the signing-certificate attribute the standard requires and, optionally, a signing time.
    /// </summary>
    /// <param name="certificate">The certificate with its key.</param>
    /// <param name="signingTime">The signing time, or <see langword="null"/> for none.</param>
    /// <param name="named">The certificate the attribute names (the signer's by default).</param>
    /// <returns>The signer.</returns>
    public static CmsSigner Signer(X509Certificate2 certificate, DateTimeOffset? signingTime = null, X509Certificate2? named = null)
    {
        var signer = new CmsSigner(certificate) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };
        signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", TimeStamps.SigningCertificate(named ?? certificate)));
        if (signingTime is { } at)
        {
            signer.SignedAttributes.Add(new Pkcs9SigningTime(at.UtcDateTime));
        }

        return signer;
    }
}
