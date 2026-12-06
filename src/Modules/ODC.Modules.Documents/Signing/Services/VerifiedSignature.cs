using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A verified signature.
/// </summary>
/// <param name="Certificate">The signer's certificate data, read from the signature.</param>
/// <param name="SignedAt">The signing time: the signature's own signing time, else the moment it was received.</param>
/// <param name="Check">Who verified it.</param>
public sealed record VerifiedSignature(SignerCertificate Certificate, DateTimeOffset SignedAt, SignatureCheck Check);
