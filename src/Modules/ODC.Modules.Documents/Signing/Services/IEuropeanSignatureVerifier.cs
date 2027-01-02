using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Verifies a signature made with a certificate issued in the EU, in a program of the signer's own (ADR 0015).
/// </summary>
internal interface IEuropeanSignatureVerifier
{
    /// <summary>
    /// Verifies a signature: the cabinet's own checks, with the trust in the certificate's issuer and in the time-stamping
    /// services taken from what the European validation service concluded about that very file.
    /// </summary>
    /// <param name="evidence">What it is checked against; the national algorithms are refused whatever it says.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The verified signature with the tool's conclusion, or the refusal.</returns>
    Task<Result<EuropeanVerification>> VerifyAsync(SignatureEvidence evidence, CancellationToken cancellationToken);
}
