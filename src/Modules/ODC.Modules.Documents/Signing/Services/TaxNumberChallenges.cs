using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The challenges that bind a taxpayer number (РНОКПП) to an account (review R2-V01): the server hands out an opaque
/// token (Data Protection, purpose <see cref="Purpose"/>) carrying the account, the number, a 256-bit random one-time
/// code and the moment it was issued, and the exact bytes the owner signs with their key in the browser — a readable
/// Ukrainian statement built from the token alone (<see cref="DataOf"/>), so the server rebuilds them without keeping
/// anything. Only a signature of those bytes confirms the number: a signature the owner made elsewhere names no account
/// of the cabinet. A token lives <see cref="Lifetime"/>, counted on the application's clock (the one clock of the
/// tokens), not on the protector's.
/// </summary>
/// <param name="dataProtection">The Data Protection provider.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class TaxNumberChallenges(IDataProtectionProvider dataProtection, TimeProvider timeProvider)
{
    /// <summary>
    /// The Data Protection purpose of the tokens.
    /// </summary>
    public const string Purpose = "ODC.Documents.TaxNumberChallenge.v1";

    /// <summary>
    /// The version of the token's layout.
    /// </summary>
    private const byte Version = 1;

    /// <summary>
    /// The length of the one-time code in bytes (256 bits).
    /// </summary>
    private const int NonceLength = 32;

    /// <summary>
    /// The length of the token's plain text: the version, the account (16 bytes), the moment (8), the code and the
    /// number.
    /// </summary>
    private const int PayloadLength = 1 + 16 + 8 + NonceLength + TaxNumber.Length;

    /// <summary>
    /// How far in the future a token's moment may lie (another server's clock).
    /// </summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The protector of the tokens.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Gets how long a challenge may be answered.
    /// </summary>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The bytes the owner signs for a challenge: the statement in UTF-8, built only from the token's content.
    /// </summary>
    /// <param name="challenge">The challenge.</param>
    /// <returns>The bytes.</returns>
    public static byte[] DataOf(TaxNumberChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"Кабінет організаційних документів (ODC): підтверджую, що РНОКПП {challenge.TaxNumber} належить моєму обліковому запису {challenge.UserId:D}. Одноразовий код: {Convert.ToHexStringLower(challenge.Nonce)}. Час: {challenge.IssuedAt.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}.");
        return Encoding.UTF8.GetBytes(text);
    }

    /// <summary>
    /// Issues a challenge for an account and its number.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="taxNumber">The account's number.</param>
    /// <returns>The opaque token and the challenge it carries.</returns>
    public (string Token, TaxNumberChallenge Challenge) Issue(Guid userId, string taxNumber)
    {
        ArgumentException.ThrowIfNullOrEmpty(taxNumber);
        if (taxNumber.Length != TaxNumber.Length || !TaxNumber.IsValid(taxNumber))
        {
            throw new ArgumentException("Not a taxpayer number.", nameof(taxNumber));
        }

        // Whole seconds: the statement names the moment to the second, and the token must rebuild it exactly.
        var now = timeProvider.GetUtcNow();
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        var challenge = new TaxNumberChallenge(userId, taxNumber, RandomNumberGenerator.GetBytes(NonceLength), issuedAt);

        var payload = new byte[PayloadLength];
        payload[0] = Version;
        userId.TryWriteBytes(payload.AsSpan(1, 16));
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(17, 8), issuedAt.ToUnixTimeSeconds());
        challenge.Nonce.CopyTo(payload.AsSpan(25, NonceLength));
        Encoding.ASCII.GetBytes(taxNumber, payload.AsSpan(25 + NonceLength));
        return (WebEncoders.Base64UrlEncode(_protector.Protect(payload)), challenge);
    }

    /// <summary>
    /// Reads a token: the challenge it carries while it is in force, else nothing (changed, of another purpose or key,
    /// expired, or not a token at all).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The challenge, or <see langword="null"/>.</returns>
    public TaxNumberChallenge? Read(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 1024)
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

        if (payload.Length != PayloadLength || payload[0] != Version)
        {
            return null;
        }

        var userId = new Guid(payload.AsSpan(1, 16));
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(17, 8)));
        var nonce = payload.AsSpan(25, NonceLength).ToArray();
        var taxNumber = Encoding.ASCII.GetString(payload.AsSpan(25 + NonceLength));
        var now = timeProvider.GetUtcNow();
        if (issuedAt > now + ClockSkew || now >= issuedAt + Lifetime || !TaxNumber.IsValid(taxNumber))
        {
            return null;
        }

        return new TaxNumberChallenge(userId, taxNumber, nonce, issuedAt);
    }
}
