using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace ODC.Modules.Identity.Profile.Services;

/// <summary>
/// The confirmations of an account's own address (review R1-X01): a changed address is unproven, and the owner proves it
/// with a six-digit code the server e-mails to it. The server keeps nothing: the browser gets an opaque token (Data
/// Protection, purpose <see cref="Purpose"/>: authenticated encryption, so the browser reads nothing of it) carrying the
/// account, the address, the code and the moment it was issued, and sends it back with the code the owner typed. The code
/// confirms the address only while the account still holds it, a token lives <see cref="Lifetime"/> on the application's
/// clock (the one clock of the tokens), and every code checked is counted by the account's lockout before it is compared
/// (<c>AccountLockout</c>, like a code of the authenticator), so neither many tokens nor parallel requests buy guesses.
/// </summary>
/// <param name="dataProtection">The Data Protection provider.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class EmailConfirmations(IDataProtectionProvider dataProtection, TimeProvider timeProvider)
{
    /// <summary>
    /// The Data Protection purpose of the tokens.
    /// </summary>
    public const string Purpose = "ODC.Identity.EmailConfirmation.v1";

    /// <summary>
    /// The number of digits of a code.
    /// </summary>
    public const int CodeLength = 6;

    /// <summary>
    /// The version of the token's layout.
    /// </summary>
    private const byte Version = 1;

    /// <summary>
    /// The length of the token's part before the address: version, account, moment, code.
    /// </summary>
    private const int FixedLength = 1 + 16 + 8 + CodeLength;

    /// <summary>
    /// The longest token read (an address is at most 256 characters).
    /// </summary>
    private const int MaxTokenLength = 4096;

    /// <summary>
    /// How far ahead of the clock an issue moment may lie (another server's clock).
    /// </summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The protector of the tokens.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Gets how long a token (and its code) is in force.
    /// </summary>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Compares a typed code with the e-mailed one in constant time; spaces and dashes are ignored.
    /// </summary>
    /// <param name="confirmation">The confirmation.</param>
    /// <param name="typed">The code the owner typed.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    public static bool Matches(EmailConfirmation confirmation, string? typed)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        var normalized = (typed ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        return normalized.Length == CodeLength
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(normalized), Encoding.ASCII.GetBytes(confirmation.Code));
    }

    /// <summary>
    /// Issues a code for an account's address.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="email">The address the code goes to.</param>
    /// <returns>The opaque token and what it carries.</returns>
    public (string Token, EmailConfirmation Confirmation) Issue(Guid userId, string email)
    {
        ArgumentException.ThrowIfNullOrEmpty(email);
        var now = timeProvider.GetUtcNow();
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var confirmation = new EmailConfirmation(userId, email, code, issuedAt);

        var address = Encoding.UTF8.GetBytes(email);
        var payload = new byte[FixedLength + address.Length];
        payload[0] = Version;
        userId.TryWriteBytes(payload.AsSpan(1, 16));
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(17, 8), issuedAt.ToUnixTimeSeconds());
        Encoding.ASCII.GetBytes(code, payload.AsSpan(25, CodeLength));
        address.CopyTo(payload.AsSpan(FixedLength));
        return (WebEncoders.Base64UrlEncode(_protector.Protect(payload)), confirmation);
    }

    /// <summary>
    /// Reads a token: what it carries while it is in force, else nothing (changed, of another purpose or key, expired, or
    /// not a token at all).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The confirmation, or <see langword="null"/>.</returns>
    public EmailConfirmation? Read(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength)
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

        if (payload.Length <= FixedLength || payload[0] != Version)
        {
            return null;
        }

        var userId = new Guid(payload.AsSpan(1, 16));
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(17, 8)));
        var code = Encoding.ASCII.GetString(payload.AsSpan(25, CodeLength));
        var email = Encoding.UTF8.GetString(payload.AsSpan(FixedLength));
        var now = timeProvider.GetUtcNow();
        if (issuedAt > now + ClockSkew || now >= issuedAt + Lifetime)
        {
            return null;
        }

        return new EmailConfirmation(userId, email, code, issuedAt);
    }
}
