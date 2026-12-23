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
/// clock (the one clock of the tokens), and every code checked is counted before it is compared by a guard of its own
/// (<see cref="EmailCodeRefusal.Limits"/>), so neither many tokens nor parallel requests buy guesses. A token issued when the browser
/// sends its previous one (of the same account and address, still in force) also carries the previous code, so the last
/// two codes e-mailed both confirm (review R1-Y03: a code that arrived after the owner asked again opened nothing). The
/// typed code is read without any white space, separator or dash (review R6-Y05: a no-break space pasted from an e-mail).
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
    /// The Data Protection purpose of the tokens that let a new authenticator be connected after a reset (audit AUTH-02): a
    /// code of one kind never serves for the other.
    /// </summary>
    public const string AuthenticatorPurpose = "ODC.Identity.AuthenticatorSetup.v1";

    /// <summary>
    /// The number of digits of a code.
    /// </summary>
    public const int CodeLength = 6;

    /// <summary>
    /// The longest token read (an address is at most 256 characters).
    /// </summary>
    public const int MaxTokenLength = 4096;

    /// <summary>
    /// The version of the token's layout.
    /// </summary>
    private const byte Version = 2;

    /// <summary>
    /// The version of the tokens issued before the previous code was carried (still read: they live ten minutes).
    /// </summary>
    private const byte FirstVersion = 1;

    /// <summary>
    /// The length of the first version's part before the address: version, account, moment, code.
    /// </summary>
    private const int FirstFixedLength = 1 + 16 + 8 + CodeLength;

    /// <summary>
    /// The length of the token's part before the address: version, account, moment, code, the previous code's moment
    /// (0 when there is none) and the previous code.
    /// </summary>
    private const int FixedLength = FirstFixedLength + 8 + CodeLength;

    /// <summary>
    /// How far ahead of the clock an issue moment may lie (another server's clock).
    /// </summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets how long a token (and its code) is in force.
    /// </summary>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Reads a typed code: its characters without white space, separators (a no-break space, a zero-width one) and dashes
    /// of any kind (review R6-Y05), like the activation's codes; whatever else it holds stays and fails the comparison.
    /// </summary>
    /// <param name="typed">The code the owner typed.</param>
    /// <returns>The code to compare.</returns>
    public static string Normalize(string? typed)
        => new([.. (typed ?? string.Empty).Where(static c => !char.IsWhiteSpace(c) && !char.IsSeparator(c) && char.GetUnicodeCategory(c) is not (UnicodeCategory.DashPunctuation or UnicodeCategory.Format))]);

    /// <summary>
    /// Compares a typed code with the codes the token accepts in constant time: its newest one, and the previous one while
    /// that is in force (review R1-Y03).
    /// </summary>
    /// <param name="confirmation">The confirmation.</param>
    /// <param name="typed">The code the owner typed (<see cref="Normalize"/> reads it).</param>
    /// <param name="now">The current moment.</param>
    /// <returns><see langword="true"/> when it is one of them.</returns>
    public static bool Matches(EmailConfirmation confirmation, string? typed, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        var normalized = Normalize(typed);
        if (normalized.Length != CodeLength || !normalized.All(char.IsAsciiDigit))
        {
            return false;
        }

        var bytes = Encoding.ASCII.GetBytes(normalized);
        var newest = CryptographicOperations.FixedTimeEquals(bytes, Encoding.ASCII.GetBytes(confirmation.Code));
        var previous = confirmation is { PreviousCode: { } code, PreviousIssuedAt: { } issued }
            && now < issued + Lifetime
            && CryptographicOperations.FixedTimeEquals(bytes, Encoding.ASCII.GetBytes(code));
#pragma warning disable S2178 // Both are compared whatever the first one gave: the time tells nothing.
        return newest | previous;
#pragma warning restore S2178
    }

    /// <summary>
    /// Issues a code for an account's address. When the browser sends the token of the code it holds — of the same
    /// account and address, still in force —, the new token accepts that code too (review R1-Y03): the last two codes
    /// e-mailed confirm, whichever arrives.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="email">The address the code goes to.</param>
    /// <param name="previousToken">The token of the code the browser holds, or <see langword="null"/>.</param>
    /// <param name="purpose">What the code is for (<see cref="Purpose"/> or <see cref="AuthenticatorPurpose"/>).</param>
    /// <returns>The opaque token and what it carries.</returns>
    public (string Token, EmailConfirmation Confirmation) Issue(Guid userId, string email, string? previousToken = null, string purpose = Purpose)
    {
        ArgumentException.ThrowIfNullOrEmpty(email);
        var now = timeProvider.GetUtcNow();
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var before = Read(previousToken, purpose) is { } held && held.UserId == userId && string.Equals(held.Email, email, StringComparison.Ordinal) ? held : null;
        var confirmation = new EmailConfirmation(userId, email, code, issuedAt, before?.Code, before?.IssuedAt);

        var address = Encoding.UTF8.GetBytes(email);
        var payload = new byte[FixedLength + address.Length];
        payload[0] = Version;
        userId.TryWriteBytes(payload.AsSpan(1, 16));
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(17, 8), issuedAt.ToUnixTimeSeconds());
        Encoding.ASCII.GetBytes(code, payload.AsSpan(25, CodeLength));
        if (before is not null)
        {
            BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(FirstFixedLength, 8), before.IssuedAt.ToUnixTimeSeconds());
            Encoding.ASCII.GetBytes(before.Code, payload.AsSpan(FirstFixedLength + 8, CodeLength));
        }

        address.CopyTo(payload.AsSpan(FixedLength));
        return (WebEncoders.Base64UrlEncode(dataProtection.CreateProtector(purpose).Protect(payload)), confirmation);
    }

    /// <summary>
    /// Reads a token: what it carries while it is in force, else nothing (changed, of another purpose or key, expired, or
    /// not a token at all).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="purpose">What the code is for.</param>
    /// <returns>The confirmation, or <see langword="null"/>.</returns>
    public EmailConfirmation? Read(string? token, string purpose = Purpose)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength)
        {
            return null;
        }

        byte[] payload;
        try
        {
            payload = dataProtection.CreateProtector(purpose).Unprotect(WebEncoders.Base64UrlDecode(token));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }

        var fixedLength = payload.Length > 0 && payload[0] == FirstVersion ? FirstFixedLength : FixedLength;
        if (payload.Length <= fixedLength || payload[0] is not (Version or FirstVersion))
        {
            return null;
        }

        var userId = new Guid(payload.AsSpan(1, 16));
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(17, 8)));
        var code = Encoding.ASCII.GetString(payload.AsSpan(25, CodeLength));
        var email = Encoding.UTF8.GetString(payload.AsSpan(fixedLength));
        var now = timeProvider.GetUtcNow();
        if (issuedAt > now + ClockSkew || now >= issuedAt + Lifetime)
        {
            return null;
        }

        if (fixedLength == FixedLength && BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(FirstFixedLength, 8)) is > 0 and var previousAt)
        {
            var previousCode = Encoding.ASCII.GetString(payload.AsSpan(FirstFixedLength + 8, CodeLength));
            return new EmailConfirmation(userId, email, code, issuedAt, previousCode, DateTimeOffset.FromUnixTimeSeconds(previousAt));
        }

        return new EmailConfirmation(userId, email, code, issuedAt);
    }
}
