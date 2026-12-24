using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// The encryption of a push message for one browser (RFC 8291 over RFC 8188, <c>aes128gcm</c>): the push service that carries
/// it learns its length and nothing else. Nothing here is of the cabinet, so it is checked against the vector of RFC 8291.
/// </summary>
internal static class PushEncryption
{
    /// <summary>
    /// The length of an uncompressed point of P-256.
    /// </summary>
    public const int PointLength = 65;

    /// <summary>
    /// The length of the browser's secret.
    /// </summary>
    public const int AuthLength = 16;

    /// <summary>
    /// The length of the salt.
    /// </summary>
    public const int SaltLength = 16;

    /// <summary>
    /// The longest text: a push service takes a body of 4096 bytes, and the header, the delimiter and the tag are among them.
    /// </summary>
    public const int MaxPlaintext = RecordSize - HeaderLength - 1 - TagLength;

    /// <summary>
    /// The size of a record; a message is always a single one.
    /// </summary>
    private const int RecordSize = 4096;

    /// <summary>
    /// The length of the header: the salt, the size of a record, the length of the key and the key.
    /// </summary>
    private const int HeaderLength = SaltLength + sizeof(uint) + 1 + PointLength;

    /// <summary>
    /// The length of the tag of AES-GCM.
    /// </summary>
    private const int TagLength = 16;

    /// <summary>
    /// The length of a coordinate of P-256.
    /// </summary>
    private const int CoordinateLength = 32;

    /// <summary>
    /// Encrypts a message with a key and a salt used once.
    /// </summary>
    /// <param name="plaintext">The message.</param>
    /// <param name="receiver">The public key of the browser (an uncompressed point, checked: <see cref="P256Point"/>).</param>
    /// <param name="auth">The secret of the browser.</param>
    /// <returns>The body of the request.</returns>
    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, byte[] receiver, byte[] auth)
    {
        using var sender = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return Encrypt(plaintext, receiver, auth, sender, RandomNumberGenerator.GetBytes(SaltLength));
    }

    /// <summary>
    /// Encrypts a message with a given key and salt (the test vector; every real message has new ones).
    /// </summary>
    /// <param name="plaintext">The message.</param>
    /// <param name="receiver">The public key of the browser.</param>
    /// <param name="auth">The secret of the browser.</param>
    /// <param name="sender">The key pair of this one message.</param>
    /// <param name="salt">The salt of this one message.</param>
    /// <returns>The body of the request.</returns>
    internal static byte[] Encrypt(ReadOnlySpan<byte> plaintext, byte[] receiver, byte[] auth, ECDiffieHellman sender, byte[] salt)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(plaintext.Length, MaxPlaintext, nameof(plaintext));
        ArgumentOutOfRangeException.ThrowIfNotEqual(receiver.Length, PointLength, nameof(receiver));
        ArgumentOutOfRangeException.ThrowIfNotEqual(auth.Length, AuthLength, nameof(auth));
        ArgumentOutOfRangeException.ThrowIfNotEqual(salt.Length, SaltLength, nameof(salt));

        using var other = ECDiffieHellman.Create(ParametersOf(receiver));
        using var otherKey = other.PublicKey;
        var senderKey = PointOf(sender.ExportParameters(includePrivateParameters: false));
        var shared = sender.DeriveRawSecretAgreement(otherKey);
        var secret = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, auth, [.. "WebPush: info\0"u8, .. receiver, .. senderKey]);
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());

        // The delimiter 2 marks the last record, which is the only one; no padding follows it.
        byte[] record = [.. plaintext, 2];
        var body = new byte[HeaderLength + record.Length + TagLength];
        salt.CopyTo(body, 0);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(SaltLength), RecordSize);
        body[SaltLength + sizeof(uint)] = PointLength;
        senderKey.CopyTo(body, HeaderLength - PointLength);
        using var cipher = new AesGcm(key, TagLength);
        cipher.Encrypt(nonce, record, body.AsSpan(HeaderLength, record.Length), body.AsSpan(HeaderLength + record.Length));
        CryptographicOperations.ZeroMemory(shared);
        CryptographicOperations.ZeroMemory(secret);
        return body;
    }

    /// <summary>
    /// Writes a public key as an uncompressed point.
    /// </summary>
    /// <param name="parameters">The key.</param>
    /// <returns>The point.</returns>
    internal static byte[] PointOf(ECParameters parameters) => [4, .. parameters.Q.X!, .. parameters.Q.Y!];

    /// <summary>
    /// Reads an uncompressed point as a public key.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <returns>The key.</returns>
    private static ECParameters ParametersOf(byte[] point) => new()
    {
        Curve = ECCurve.NamedCurves.nistP256,
        Q = new ECPoint { X = point[1..(1 + CoordinateLength)], Y = point[(1 + CoordinateLength)..] },
    };
}
