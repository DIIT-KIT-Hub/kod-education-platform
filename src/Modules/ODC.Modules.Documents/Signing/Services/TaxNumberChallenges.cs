using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The challenges that bind a taxpayer number (РНОКПП) to an account (review R2-V01): the server hands out an opaque
/// token (Data Protection, purpose <see cref="Purpose"/>) carrying the account, the number, a 256-bit random one-time
/// code, the account's e-mail, the cabinet's public address and the moment it was issued, and the exact bytes the owner
/// signs with their key in the browser — a readable Ukrainian statement built from the token alone (<see cref="DataOf"/>;
/// review R2-X04: a server whose <see cref="EmailOptions.SiteUrl"/> was changed or differs between the issue and the
/// confirmation rebuilds the very bytes that were signed), so the server rebuilds them without keeping anything until the statement confirms a number: then its digest is kept
/// with the evidence and the same statement never confirms again (review R2-W03, <c>SignerTaxNumbers.ConfirmAsync</c>),
/// so the code is one-time indeed. Only a signature of those bytes confirms the number: a signature
/// the owner made elsewhere names no account of the cabinet. The statement names the cabinet by its name and public
/// address (<see cref="EmailOptions.SiteUrl"/>), the number, the account by its e-mail and identifier, the one-time code
/// and the moment (reviews R2-W02, R3-W06, R6-W01: it named only the identifier, a statement that could be shown to
/// the owner as anything), and the browser shows it whole before the key signs it. A token lives
/// <see cref="Lifetime"/>, counted on the application's clock (the one clock of the tokens), not on the protector's.
/// </summary>
/// <param name="dataProtection">The Data Protection provider.</param>
/// <param name="emailOptions">The e-mail settings (the public address of the cabinet).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class TaxNumberChallenges(IDataProtectionProvider dataProtection, IOptions<EmailOptions> emailOptions, TimeProvider timeProvider)
{
    /// <summary>
    /// The Data Protection purpose of the tokens (version 3 carries the cabinet's address: an earlier token is no longer
    /// read).
    /// </summary>
    public const string Purpose = "ODC.Documents.TaxNumberChallenge.v3";

    /// <summary>
    /// The name of the cabinet the statement names.
    /// </summary>
    public const string CabinetName = "Кабінет організаційних документів (ODC)";

    /// <summary>
    /// The error code of a challenge that confirms nothing: not in force, not this account's, not of the number or the
    /// address it holds now, or answered before (review R2-W03: its one-time code confirms once).
    /// </summary>
    public const string InvalidCode = "tax_number_challenge_invalid";

    /// <summary>
    /// The longest address of the cabinet a token carries, in bytes of UTF-8 (the start refuses a longer
    /// <c>Email:SiteUrl</c>).
    /// </summary>
    public const int MaxSiteLength = EmailOptions.SiteUrlMaxLength;

    /// <summary>
    /// The version of the token's layout.
    /// </summary>
    private const byte Version = 3;

    /// <summary>
    /// The length of the one-time code in bytes (256 bits).
    /// </summary>
    private const int NonceLength = 32;

    /// <summary>
    /// The length of the token's plain text before its two addresses: the version, the account (16 bytes), the moment (8),
    /// the code, the number and the length of the cabinet's address (2). The cabinet's address in UTF-8 follows, then the
    /// e-mail in UTF-8 to the end.
    /// </summary>
    private const int FixedLength = 1 + 16 + 8 + NonceLength + TaxNumber.Length + sizeof(ushort);

    /// <summary>
    /// The longest token read: the fixed part and both addresses at their longest in UTF-8, protected and in base64url, with room.
    /// </summary>
    private const int MaxTokenLength = 4096;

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
    /// The refusal of a challenge that confirms nothing (<see cref="InvalidCode"/>).
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Invalid() => Error.Validation(
        Texts.T("Запит на підтвердження РНОКПП недійсний або застарів. Підтвердьте РНОКПП ще раз."),
        InvalidCode);

    /// <summary>
    /// The bytes the owner signs for a challenge: the statement in UTF-8 (lines ended by a line feed), built from the
    /// token's content alone. The browser shows exactly this text before signing it.
    /// </summary>
    /// <param name="challenge">The challenge.</param>
    /// <returns>The bytes.</returns>
    public static byte[] DataOf(TaxNumberChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"""
            Заява про підтвердження РНОКПП

            Кабінет: {CabinetName}, {challenge.SiteUrl}
            Я підтверджую, що реєстраційний номер облікової картки платника податків (РНОКПП) {challenge.TaxNumber} належить мені, і прив'язую його до свого облікового запису в цьому кабінеті.
            Обліковий запис: {challenge.Email} (ідентифікатор {challenge.UserId:D})
            Одноразовий код: {Convert.ToHexStringLower(challenge.Nonce)}
            Час (UTC): {challenge.IssuedAt.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}
            Цим підписом я підтверджую лише РНОКПП і не підписую жодного документа.

            """);
        return Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Issues a challenge for an account and its number.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="taxNumber">The account's number.</param>
    /// <param name="email">The account's e-mail.</param>
    /// <returns>The opaque token and the challenge it carries.</returns>
    public (string Token, TaxNumberChallenge Challenge) Issue(Guid userId, string taxNumber, string email)
    {
        ArgumentException.ThrowIfNullOrEmpty(taxNumber);
        ArgumentException.ThrowIfNullOrEmpty(email);
        if (taxNumber.Length != TaxNumber.Length || !TaxNumber.IsValid(taxNumber))
        {
            throw new ArgumentException("Not a taxpayer number.", nameof(taxNumber));
        }

        var site = emailOptions.Value.SiteUrl.TrimEnd('/');
        var siteBytes = Encoding.UTF8.GetBytes(site);
        if (siteBytes.Length is 0 or > MaxSiteLength)
        {
            throw new InvalidOperationException("Email:SiteUrl is empty or too long for a statement about a taxpayer number.");
        }

        // Whole seconds: the statement names the moment to the second, and the token must rebuild it exactly.
        var now = timeProvider.GetUtcNow();
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        var challenge = new TaxNumberChallenge(userId, taxNumber, email, site, RandomNumberGenerator.GetBytes(NonceLength), issuedAt);

        var address = Encoding.UTF8.GetBytes(email);
        var payload = new byte[FixedLength + siteBytes.Length + address.Length];
        payload[0] = Version;
        userId.TryWriteBytes(payload.AsSpan(1, 16));
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(17, 8), issuedAt.ToUnixTimeSeconds());
        challenge.Nonce.CopyTo(payload.AsSpan(25, NonceLength));
        Encoding.ASCII.GetBytes(taxNumber, payload.AsSpan(25 + NonceLength, TaxNumber.Length));
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(FixedLength - sizeof(ushort), sizeof(ushort)), (ushort)siteBytes.Length);
        siteBytes.CopyTo(payload.AsSpan(FixedLength));
        address.CopyTo(payload.AsSpan(FixedLength + siteBytes.Length));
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

        // The cabinet's address and at least one byte of the e-mail after it.
        var siteLength = BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(FixedLength - sizeof(ushort), sizeof(ushort)));
        if (siteLength is 0 or > MaxSiteLength || payload.Length <= FixedLength + siteLength)
        {
            return null;
        }

        var userId = new Guid(payload.AsSpan(1, 16));
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(17, 8)));
        var nonce = payload.AsSpan(25, NonceLength).ToArray();
        var taxNumber = Encoding.ASCII.GetString(payload.AsSpan(25 + NonceLength, TaxNumber.Length));
        var site = Encoding.UTF8.GetString(payload.AsSpan(FixedLength, siteLength));
        var email = Encoding.UTF8.GetString(payload.AsSpan(FixedLength + siteLength));
        var now = timeProvider.GetUtcNow();
        if (issuedAt > now + ClockSkew || now >= issuedAt + Lifetime || !TaxNumber.IsValid(taxNumber))
        {
            return null;
        }

        return new TaxNumberChallenge(userId, taxNumber, email, site, nonce, issuedAt);
    }
}
