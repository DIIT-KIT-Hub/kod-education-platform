using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ODC.Modules.Notifications.Push.Dtos;
using ODC.Modules.Notifications.Push.Services;

namespace ODC.Modules.Notifications.UnitTests.Push;

/// <summary>
/// A browser with a subscription: its keys, and the reading of the messages encrypted for it (RFC 8291, the receiver's side).
/// </summary>
internal sealed class SoftwareBrowser : IDisposable
{
    /// <summary>
    /// The key pair of the subscription.
    /// </summary>
    private readonly ECDiffieHellman _key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>
    /// The secret of the subscription.
    /// </summary>
    private readonly byte[] _auth = RandomNumberGenerator.GetBytes(PushEncryption.AuthLength);

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareBrowser"/> class.
    /// </summary>
    /// <param name="endpoint">Its address at the push service.</param>
    public SoftwareBrowser(string endpoint) => Subscription = new PushSubscriptionRequestDto(
        endpoint,
        Base64Url.EncodeToString(PushEncryption.PointOf(_key.ExportParameters(includePrivateParameters: false))),
        Base64Url.EncodeToString(_auth));

    /// <summary>
    /// Gets what the browser tells the cabinet.
    /// </summary>
    public PushSubscriptionRequestDto Subscription { get; }

    public void Dispose() => _key.Dispose();

    /// <summary>
    /// Reads a message.
    /// </summary>
    /// <param name="body">The body of the request.</param>
    /// <returns>The text.</returns>
    public string Read(byte[] body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var salt = body[..16];
        var sender = body[21..86];
        using var other = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = sender[1..33], Y = sender[33..] },
        });
        using var otherKey = other.PublicKey;
        var mine = PushEncryption.PointOf(_key.ExportParameters(includePrivateParameters: false));
        var secret = HKDF.DeriveKey(HashAlgorithmName.SHA256, _key.DeriveRawSecretAgreement(otherKey), 32, _auth, [.. "WebPush: info\0"u8, .. mine, .. sender]);
        using var cipher = new AesGcm(HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray()), 16);
        var record = new byte[body.Length - 86 - 16];
        cipher.Decrypt(HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 12, salt, "Content-Encoding: nonce\0"u8.ToArray()), body.AsSpan(86, record.Length), body.AsSpan(86 + record.Length), record);
        Assert.Equal(2, record[^1]);
        return Encoding.UTF8.GetString(record[..^1]);
    }
}
