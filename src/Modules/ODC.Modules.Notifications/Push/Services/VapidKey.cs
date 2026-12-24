using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// The key pair the cabinet proves itself to the push services with (VAPID, RFC 8292): the browser binds a subscription to its
/// public half, and only messages signed by the private one are taken for that subscription.
/// </summary>
internal sealed class VapidKey
{
    /// <summary>
    /// How long a token is accepted: a service refuses more than a day.
    /// </summary>
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(12);

    /// <summary>
    /// The first part of every token.
    /// </summary>
    private static readonly string Header = Base64Url.EncodeToString("""{"typ":"JWT","alg":"ES256"}"""u8);

    /// <summary>
    /// The private key (PKCS #8).
    /// </summary>
    private readonly byte[] _privateKey;

    /// <summary>
    /// Initializes a new instance of the <see cref="VapidKey"/> class.
    /// </summary>
    /// <param name="privateKey">The private key (PKCS #8).</param>
    public VapidKey(byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        _privateKey = privateKey;
        using var key = Open();
        PublicKey = Base64Url.EncodeToString(PushEncryption.PointOf(key.ExportParameters(includePrivateParameters: false)));
    }

    /// <summary>
    /// Gets the public key as the browsers take it: an uncompressed point in base64url.
    /// </summary>
    public string PublicKey { get; }

    /// <summary>
    /// Makes the private key of a new pair.
    /// </summary>
    /// <returns>The key (PKCS #8).</returns>
    public static byte[] Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportPkcs8PrivateKey();
    }

    /// <summary>
    /// Signs a token for a push service.
    /// </summary>
    /// <param name="audience">The origin of the service.</param>
    /// <param name="subject">The contact of whoever runs the cabinet.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The token (a JWT, ES256).</returns>
    public string Sign(string audience, string subject, DateTimeOffset now)
    {
        var claims = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["aud"] = audience,
            ["exp"] = (now + TokenLifetime).ToUnixTimeSeconds(),
            ["sub"] = subject,
        });
        var signed = $"{Header}.{Base64Url.EncodeToString(claims)}";
        using var key = Open();
        var signature = key.SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{signed}.{Base64Url.EncodeToString(signature)}";
    }

    /// <summary>
    /// Opens the key: one object must not be used by several threads at once.
    /// </summary>
    /// <returns>The key.</returns>
    private ECDsa Open()
    {
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(_privateKey, out _);
        return key;
    }
}
