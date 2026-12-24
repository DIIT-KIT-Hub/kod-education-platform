using System.Buffers.Text;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// Reads the keys a browser gives with its subscription.
/// </summary>
internal static class PushKeys
{
    /// <summary>
    /// Checks the public key and the secret and writes them the one way they are kept.
    /// </summary>
    /// <param name="p256dh">The public key: an uncompressed point of P-256 in base64url.</param>
    /// <param name="auth">The secret: 16 bytes in base64url.</param>
    /// <returns>The keys, or <see langword="null"/> when they are not such.</returns>
    public static (string P256dh, string Auth)? Find(string? p256dh, string? auth)
    {
        if (p256dh is null || auth is null || !Base64Url.IsValid(p256dh, out var pointLength) || !Base64Url.IsValid(auth, out var authLength)
            || pointLength != PushEncryption.PointLength || authLength != PushEncryption.AuthLength)
        {
            return null;
        }

        var point = Read(p256dh);
        return P256Point.IsValid(point) ? (Base64Url.EncodeToString(point), Base64Url.EncodeToString(Read(auth))) : null;
    }

    /// <summary>
    /// Reads a checked key.
    /// </summary>
    /// <param name="text">The key in base64url.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Read(string text) => Base64Url.DecodeFromChars(text);
}
