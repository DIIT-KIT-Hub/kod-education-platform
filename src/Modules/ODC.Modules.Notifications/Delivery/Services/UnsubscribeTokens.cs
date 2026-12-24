using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// The tokens of the unsubscribe links: the account, the category and the moment of issue, encrypted and signed with Data
/// Protection under a purpose of their own, so nobody reads the account from a link nor makes one. A token can only stop
/// e-mails, may be used again (it changes nothing the second time) and is not stored.
/// </summary>
/// <param name="dataProtection">Data Protection.</param>
/// <param name="time">The clock.</param>
internal sealed class UnsubscribeTokens(IDataProtectionProvider dataProtection, TimeProvider time)
{
    /// <summary>
    /// The longest token read.
    /// </summary>
    public const int MaxLength = 512;

    /// <summary>
    /// The purpose of the encryption.
    /// </summary>
    internal const string Purpose = "ODC.Notifications.Unsubscribe.v1";

    /// <summary>
    /// How long a link works.
    /// </summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>
    /// The first byte: the form of the payload.
    /// </summary>
    private const byte Version = 1;

    /// <summary>
    /// In place of a category: every e-mail about notifications.
    /// </summary>
    private const byte Everything = byte.MaxValue;

    /// <summary>
    /// The length of the payload: the version, the account, the category and the moment.
    /// </summary>
    private const int Length = 1 + 16 + 1 + 8;

    /// <summary>
    /// How far a token may come from the future (the clocks of several servers).
    /// </summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Protects the payloads.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Makes the token of a link.
    /// </summary>
    /// <param name="target">What it stops.</param>
    /// <returns>The token (base64url).</returns>
    public string Create(UnsubscribeTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var payload = new byte[Length];
        payload[0] = Version;
        target.UserId.TryWriteBytes(payload.AsSpan(1, 16));
        payload[17] = target.Category is { } category ? (byte)category : Everything;
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(18), time.GetUtcNow().ToUnixTimeSeconds());
        return WebEncoders.Base64UrlEncode(_protector.Protect(payload));
    }

    /// <summary>
    /// Reads a token.
    /// </summary>
    /// <param name="token">The token as it came.</param>
    /// <returns>What it stops, or <see langword="null"/> for one that is changed, expired or of another purpose.</returns>
    public UnsubscribeTarget? Read(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > MaxLength)
        {
            return null;
        }

        byte[] payload;
        try
        {
            payload = _protector.Unprotect(WebEncoders.Base64UrlDecode(token));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }

        if (payload.Length != Length || payload[0] != Version)
        {
            return null;
        }

        var age = time.GetUtcNow().ToUnixTimeSeconds() - BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(18));
        if (age > Lifetime.TotalSeconds || age < -ClockSkew.TotalSeconds)
        {
            return null;
        }

        var user = new Guid(payload.AsSpan(1, 16));
        if (payload[17] == Everything)
        {
            return new UnsubscribeTarget(user, null);
        }

        var category = (NotificationCategory)payload[17];
        return Enum.IsDefined(category) ? new UnsubscribeTarget(user, category) : null;
    }
}
