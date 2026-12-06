using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Signing.Domain;

/// <summary>
/// What the server read from the signature of a <see cref="SignedFile"/>: the certificate, the time and who verified it,
/// or the reason it was not verified. Nothing of it comes from the browser.
/// </summary>
/// <param name="Certificate">The certificate, or <see langword="null"/>.</param>
/// <param name="SignedAt">The signing time, or <see langword="null"/>.</param>
/// <param name="Check">Who verified the signature, or <see langword="null"/>.</param>
/// <param name="Reason">The code of the reason it was not verified, or <see langword="null"/>.</param>
public sealed record SignedFileVerification(SignerCertificate? Certificate, DateTimeOffset? SignedAt, SignatureCheck? Check, string? Reason)
{
    /// <summary>
    /// A signature the server verified.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="signedAt">The signing time.</param>
    /// <param name="check">Who verified it.</param>
    /// <returns>The verification.</returns>
    public static SignedFileVerification Verified(SignerCertificate certificate, DateTimeOffset signedAt, SignatureCheck check) => new(certificate, signedAt, check, null);

    /// <summary>
    /// A signature the server did not verify.
    /// </summary>
    /// <param name="reason">The code of the reason.</param>
    /// <returns>The verification.</returns>
    public static SignedFileVerification NotVerified(string reason) => new(null, null, null, reason);
}
