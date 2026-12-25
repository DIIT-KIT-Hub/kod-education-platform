using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A verified signature.
/// </summary>
/// <param name="Certificate">The signer's certificate data, read from the signature.</param>
/// <param name="SignedAt">The signing time: the signature's own signing time, else the moment it was received.</param>
/// <param name="Check">Who verified it.</param>
/// <param name="Level">The level the server found in the signature (<see cref="SignatureLevels"/>).</param>
/// <param name="Seal">The organization the certificate of a seal names, or <see langword="null"/> for a person's signature.</param>
public sealed record VerifiedSignature(SignerCertificate Certificate, DateTimeOffset SignedAt, SignatureCheck Check, string Level, SealOwner? Seal = null);
