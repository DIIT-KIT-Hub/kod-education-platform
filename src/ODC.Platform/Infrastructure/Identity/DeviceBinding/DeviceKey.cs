using System.Buffers.Text;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace ODC.Platform.Infrastructure.Identity.DeviceBinding;

/// <summary>
/// The public half of the key a browser made for a sign-in. Its algorithm is fixed when it is read and never taken from a
/// later proof (RFC 8725 §3.1).
/// </summary>
/// <param name="algorithm">The algorithm of its signatures.</param>
/// <param name="subjectPublicKeyInfo">The key as it is stored.</param>
public sealed class DeviceKey(DeviceKeyAlgorithm algorithm, byte[] subjectPublicKeyInfo)
{
    /// <summary>
    /// The longest stored key: RSA of 4096 bits takes 550 bytes.
    /// </summary>
    public const int MaxLength = 600;

    /// <summary>
    /// The length of a coordinate of P-256.
    /// </summary>
    private const int CoordinateLength = 32;

    /// <summary>
    /// The length of an ES256 signature in a JWS: <c>r ‖ s</c> (RFC 7518 §3.4).
    /// </summary>
    private const int EcSignatureLength = 2 * CoordinateLength;

    /// <summary>
    /// The shortest RSA modulus, in bits.
    /// </summary>
    private const int MinRsaBits = 2048;

    /// <summary>
    /// The longest RSA modulus, in bits: a longer one only makes every check slower.
    /// </summary>
    private const int MaxRsaBits = 4096;

    /// <summary>
    /// The only public exponent taken (65537).
    /// </summary>
    private static readonly byte[] RsaExponent = [1, 0, 1];

    /// <summary>
    /// The prime of the field of P-256 (FIPS 186-5, NIST SP 800-186 §3.2.1.3).
    /// </summary>
    private static readonly BigInteger P256Prime = ReadNumber("FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF");

    /// <summary>
    /// The coefficient b of P-256: y² = x³ − 3x + b.
    /// </summary>
    private static readonly BigInteger P256B = ReadNumber("5AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B");

    /// <summary>
    /// Gets the algorithm of its signatures.
    /// </summary>
    public DeviceKeyAlgorithm Algorithm { get; } = algorithm;

    /// <summary>
    /// Gets the key (X.509 SubjectPublicKeyInfo).
    /// </summary>
    public byte[] SubjectPublicKeyInfo { get; } = subjectPublicKeyInfo;

    /// <summary>
    /// Reads a key from a JWK (RFC 7517): P-256 for ES256, RSA of 2048 to 4096 bits for RS256, nothing else.
    /// </summary>
    /// <param name="jwk">The JWK.</param>
    /// <param name="algorithm">The algorithm the proof names.</param>
    /// <returns>The key, or <see langword="null"/> when it is no such key.</returns>
    public static DeviceKey? FromJwk(JsonElement jwk, DeviceKeyAlgorithm algorithm)
    {
        if (jwk.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        try
        {
            // A private member has no business here: whoever sends one has no key bound to a device.
            if (jwk.TryGetProperty("d", out _))
            {
                return null;
            }

            return algorithm == DeviceKeyAlgorithm.Es256 ? ReadEc(jwk) : ReadRsa(jwk);
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException or ArgumentException or InvalidOperationException)
        {
            // A key the platform refuses to import; each one says so in its own way. And a member whose text or name holds an
            // escape that stands for no Unicode text (a lone surrogate) cannot be read at all (review R1-D05).
            return null;
        }
    }

    /// <summary>
    /// Whether a signature was made with the private half of this key.
    /// </summary>
    /// <param name="data">What was signed.</param>
    /// <param name="signature">The signature, in the form of a JWS.</param>
    /// <returns>The result.</returns>
    public bool Verify(byte[] data, byte[] signature)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(signature);
        try
        {
            if (Algorithm == DeviceKeyAlgorithm.Es256)
            {
                using var ec = ECDsa.Create();
                ec.ImportSubjectPublicKeyInfo(SubjectPublicKeyInfo, out _);
                return signature.Length == EcSignatureLength
                    && ec.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }

            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(SubjectPublicKeyInfo, out _);
            return rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads a P-256 key.
    /// </summary>
    /// <param name="jwk">The JWK.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    private static DeviceKey? ReadEc(JsonElement jwk)
    {
        if (ReadText(jwk, "kty") != "EC" || ReadText(jwk, "crv") != "P-256"
            || ReadBytes(jwk, "x") is not { Length: CoordinateLength } x
            || ReadBytes(jwk, "y") is not { Length: CoordinateLength } y
            || !IsOnP256(x, y))
        {
            return null;
        }

        using var ec = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = x, Y = y } });
        return new DeviceKey(DeviceKeyAlgorithm.Es256, ec.ExportSubjectPublicKeyInfo());
    }

    /// <summary>
    /// Whether a point lies on P-256 (RFC 7518 §6.2.1, SEC 1 §3.2.2.1: a public key is validated before it is used). The
    /// platforms check it themselves on import, each with an error of its own; the cabinet does not depend on which.
    /// </summary>
    /// <param name="x">The x coordinate, big-endian.</param>
    /// <param name="y">The y coordinate, big-endian.</param>
    /// <returns>The result.</returns>
    private static bool IsOnP256(byte[] x, byte[] y)
    {
        var px = new BigInteger(x, isUnsigned: true, isBigEndian: true);
        var py = new BigInteger(y, isUnsigned: true, isBigEndian: true);
        if (px >= P256Prime || py >= P256Prime)
        {
            return false;
        }

        var right = ((px * px * px) - (3 * px) + P256B) % P256Prime;
        if (right.Sign < 0)
        {
            right += P256Prime;
        }

        return (py * py) % P256Prime == right;
    }

    /// <summary>
    /// Reads a number written in hexadecimal digits.
    /// </summary>
    /// <param name="hex">The digits.</param>
    /// <returns>The number.</returns>
    private static BigInteger ReadNumber(string hex) => new(Convert.FromHexString(hex), isUnsigned: true, isBigEndian: true);

    /// <summary>
    /// Reads an RSA key.
    /// </summary>
    /// <param name="jwk">The JWK.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    private static DeviceKey? ReadRsa(JsonElement jwk)
    {
        // The first byte of the modulus holds its highest bit (RFC 7518 §6.3.1.1: no leading zeros), so the length is the
        // strength it claims.
        if (ReadText(jwk, "kty") != "RSA"
            || ReadBytes(jwk, "n") is not { Length: >= MinRsaBits / 8 and <= MaxRsaBits / 8 } modulus
            || modulus[0] < 0x80
            || ReadBytes(jwk, "e") is not { } exponent
            || !exponent.AsSpan().SequenceEqual(RsaExponent))
        {
            return null;
        }

        using var rsa = RSA.Create(new RSAParameters { Modulus = modulus, Exponent = exponent });
        return new DeviceKey(DeviceKeyAlgorithm.Rs256, rsa.ExportSubjectPublicKeyInfo());
    }

    /// <summary>
    /// Reads a text member.
    /// </summary>
    /// <param name="jwk">The JWK.</param>
    /// <param name="name">The member.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? ReadText(JsonElement jwk, string name)
        => jwk.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// Reads a member of base64url bytes.
    /// </summary>
    /// <param name="jwk">The JWK.</param>
    /// <param name="name">The member.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    private static byte[]? ReadBytes(JsonElement jwk, string name)
    {
        try
        {
            return ReadText(jwk, name) is { } text ? Base64Url.DecodeFromChars(text) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
