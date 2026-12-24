using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ODC.Testing.Tools;

/// <summary>
/// The device of a browser that binds its sign-ins (W3C Device Bound Session Credentials): it holds a key and signs the
/// server's challenges with it, like the TPM behind Chrome. Everything a hostile browser could change can be changed before
/// the signature is made.
/// </summary>
public sealed class SoftwareDevice : IDisposable
{
    /// <summary>
    /// The key of an ES256 device.
    /// </summary>
    private readonly ECDsa? _ec;

    /// <summary>
    /// The key of an RS256 device.
    /// </summary>
    private readonly RSA? _rsa;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareDevice"/> class with a P-256 key.
    /// </summary>
    public SoftwareDevice()
        : this(ECCurve.NamedCurves.nistP256)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareDevice"/> class with an elliptic curve key.
    /// </summary>
    /// <param name="curve">The curve.</param>
    public SoftwareDevice(ECCurve curve) => _ec = ECDsa.Create(curve);

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareDevice"/> class with an RSA key.
    /// </summary>
    /// <param name="rsaBits">The length of the key.</param>
    public SoftwareDevice(int rsaBits) => _rsa = RSA.Create(rsaBits);

    /// <summary>
    /// Gets the public key as the server stores it (SubjectPublicKeyInfo).
    /// </summary>
    public byte[] PublicKey => _ec?.ExportSubjectPublicKeyInfo() ?? _rsa!.ExportSubjectPublicKeyInfo();

    /// <summary>
    /// Gets a value indicating whether an ES256 signature is written in DER instead of the form of a JWS.
    /// </summary>
    public bool SignsInDer { get; init; }

    /// <summary>
    /// Writes an object as a part of a JWS.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <returns>The part.</returns>
    public static string Part(JsonNode value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(value));
    }

    /// <summary>
    /// The public key as a JWK.
    /// </summary>
    /// <returns>A new object.</returns>
    public JsonObject Jwk()
    {
        if (_rsa is not null)
        {
            var parameters = _rsa.ExportParameters(includePrivateParameters: false);
            return new JsonObject
            {
                ["kty"] = "RSA",
                ["n"] = Base64Url.EncodeToString(parameters.Modulus),
                ["e"] = Base64Url.EncodeToString(parameters.Exponent),
            };
        }

        var point = _ec!.ExportParameters(includePrivateParameters: false).Q;
        return new JsonObject
        {
            ["kty"] = "EC",
            ["crv"] = _ec.KeySize == 256 ? "P-256" : $"P-{_ec.KeySize}",
            ["x"] = Base64Url.EncodeToString(point.X),
            ["y"] = Base64Url.EncodeToString(point.Y),
        };
    }

    /// <summary>
    /// Signs a challenge.
    /// </summary>
    /// <param name="challenge">The challenge.</param>
    /// <param name="withKey">Whether the header brings the public key, as at a registration.</param>
    /// <param name="change">Changes the header and the payload before they are signed.</param>
    /// <returns>The proof.</returns>
    public string Prove(string challenge, bool withKey, Action<JsonObject, JsonObject>? change = null)
    {
        var header = new JsonObject { ["typ"] = "dbsc+jwt", ["alg"] = _rsa is null ? "ES256" : "RS256" };
        if (withKey)
        {
            header["jwk"] = Jwk();
        }

        var payload = new JsonObject { ["jti"] = challenge };
        change?.Invoke(header, payload);
        return Sign($"{Part(header)}.{Part(payload)}");
    }

    /// <summary>
    /// Signs two parts of a JWS as they are.
    /// </summary>
    /// <param name="parts">The header and the payload.</param>
    /// <returns>The proof.</returns>
    public string Sign(string parts)
    {
        var data = Encoding.ASCII.GetBytes(parts);
        var format = SignsInDer ? DSASignatureFormat.Rfc3279DerSequence : DSASignatureFormat.IeeeP1363FixedFieldConcatenation;
        var signature = _ec?.SignData(data, HashAlgorithmName.SHA256, format) ?? _rsa!.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{parts}.{Base64Url.EncodeToString(signature)}";
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _ec?.Dispose();
        _rsa?.Dispose();
    }
}
