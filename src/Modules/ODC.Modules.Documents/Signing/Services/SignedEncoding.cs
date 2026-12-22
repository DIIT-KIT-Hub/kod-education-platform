using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What certificates, revocation lists and OCSP answers have in common: a value, the algorithm and the signature of its
/// very encoding. .NET verifies such a signature only as part of a chain, so it is verified here where the server knows
/// the algorithm (SHA-2 with RSA or ECDSA, within <see cref="SignatureAlgorithms"/>).
/// </summary>
/// <param name="Signed">The encoding that is signed.</param>
/// <param name="Algorithm">The signature algorithm.</param>
/// <param name="Signature">The signature.</param>
/// <param name="Rest">What follows the signature (the certificates of an OCSP answer).</param>
internal sealed record SignedEncoding(ReadOnlyMemory<byte> Signed, string Algorithm, byte[] Signature, ReadOnlyMemory<byte> Rest)
{
    /// <summary>
    /// The algorithms verified here: whether the key is ECDSA (else RSA), and the hash.
    /// </summary>
    private static readonly Dictionary<string, (bool Ecdsa, HashAlgorithmName Hash)> Algorithms = new(StringComparer.Ordinal)
    {
        ["1.2.840.113549.1.1.11"] = (false, HashAlgorithmName.SHA256),
        ["1.2.840.113549.1.1.12"] = (false, HashAlgorithmName.SHA384),
        ["1.2.840.113549.1.1.13"] = (false, HashAlgorithmName.SHA512),
        ["1.2.840.10045.4.3.2"] = (true, HashAlgorithmName.SHA256),
        ["1.2.840.10045.4.3.3"] = (true, HashAlgorithmName.SHA384),
        ["1.2.840.10045.4.3.4"] = (true, HashAlgorithmName.SHA512),
    };

    /// <summary>
    /// Reads a signed value.
    /// </summary>
    /// <param name="encoded">The value.</param>
    /// <returns>Its parts, or <see langword="null"/> when it is none.</returns>
    public static SignedEncoding? Read(ReadOnlyMemory<byte> encoded)
    {
        try
        {
            var outer = new AsnReader(encoded, AsnEncodingRules.BER).ReadSequence();
            var signed = outer.ReadEncodedValue();
            var algorithm = outer.ReadSequence().ReadObjectIdentifier();
            var signature = outer.ReadBitString(out _);
            return new SignedEncoding(signed, algorithm, signature, outer.HasData ? outer.PeekEncodedValue() : default);
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the key of a certificate made the signature.
    /// </summary>
    /// <param name="signer">The certificate.</param>
    /// <returns>Whether it did, or <see langword="null"/> when the server does not know the algorithm.</returns>
    public bool? VerifiedBy(X509Certificate2 signer)
    {
        ArgumentNullException.ThrowIfNull(signer);
        if (!Algorithms.TryGetValue(Algorithm, out var algorithm))
        {
            return null;
        }

        try
        {
            if (algorithm.Ecdsa)
            {
                using var ecdsa = signer.GetECDsaPublicKey();
                return ecdsa is not null && SignatureAlgorithms.IsStrong(ecdsa) && ecdsa.VerifyData(Signed.Span, Signature, algorithm.Hash, DSASignatureFormat.Rfc3279DerSequence);
            }

            using var rsa = signer.GetRSAPublicKey();
            return rsa is not null && SignatureAlgorithms.IsStrong(rsa) && rsa.VerifyData(Signed.Span, Signature, algorithm.Hash, RSASignaturePadding.Pkcs1);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
