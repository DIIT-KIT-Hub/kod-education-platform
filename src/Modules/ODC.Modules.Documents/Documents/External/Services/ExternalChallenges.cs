using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// The statement a person without an account signs before they see anything of the document, like that of a taxpayer number
/// (<see cref="TaxNumberChallenges"/>): the token keeps what it is made of, encrypted, and nothing is stored until it is
/// signed. It says that it signs no document, so nobody can be led to sign one by it.
/// </summary>
/// <param name="dataProtection">Encrypts the token.</param>
/// <param name="email">The address of the cabinet.</param>
/// <param name="time">The clock.</param>
internal sealed class ExternalChallenges(IDataProtectionProvider dataProtection, IOptions<EmailOptions> email, TimeProvider time)
{
    /// <summary>
    /// The purpose of the encryption.
    /// </summary>
    public const string Purpose = "ODC.Documents.ExternalChallenge.v1";

    /// <summary>
    /// The code of the refusal of a token that is changed, expired, used or of another invitation.
    /// </summary>
    public const string InvalidCode = "external_challenge_invalid";

    /// <summary>
    /// The longest token.
    /// </summary>
    public const int MaxTokenLength = 8192;

    /// <summary>
    /// The random bytes of a statement.
    /// </summary>
    private const int NonceLength = 32;

    /// <summary>
    /// How far the clocks of two servers may differ.
    /// </summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Encrypts the token.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Gets how long a statement may be signed.
    /// </summary>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets how long a statement may be signed in a program of the person's own: it is downloaded, signed there and brought back.
    /// </summary>
    public static TimeSpan EuropeanLifetime { get; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// How long a statement may be signed.
    /// </summary>
    /// <param name="challenge">The statement.</param>
    /// <returns>The time from its issue.</returns>
    public static TimeSpan LifetimeOf(ExternalChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        return challenge.Format is null ? Lifetime : EuropeanLifetime;
    }

    /// <summary>
    /// The lines of the statement a person with a certificate issued in the EU signs: in English, then in Ukrainian, the same
    /// facts in both. Fixed texts, whatever the language of the page: the statement is evidence both sides must be able to read.
    /// </summary>
    /// <param name="challenge">The statement.</param>
    /// <returns>The lines; an empty one parts the two languages.</returns>
    public static List<string> EuropeanLinesOf(ExternalChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        var at = challenge.IssuedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var invitation = challenge.InvitationId.ToString("D", CultureInfo.InvariantCulture);
        return
        [
            "Statement of the person invited to sign a document",
            $"Cabinet: Organizational Documents Cabinet (ODC), {challenge.SiteUrl}",
            $"Organization that sent the invitation: {challenge.Organization}",
            $"Invitation: {invitation}",
            "I confirm that this invitation was sent to me and that the key this statement is signed with is mine.",
            $"One-time code: {challenge.Nonce}",
            $"Time (UTC): {at}",
            "With this signature I only confirm who I am; I sign no document with it.",
            string.Empty,
            "Заява особи, яку запросили підписати документ",
            $"Кабінет: {TaxNumberChallenges.CabinetName}, {challenge.SiteUrl}",
            $"Організація, яка надіслала запрошення: {challenge.Organization}",
            $"Запрошення: {invitation}",
            "Я підтверджую, що це запрошення надіслано мені, а ключ, яким підписано цю заяву, належить мені.",
            $"Одноразовий код: {challenge.Nonce}",
            $"Час (UTC): {at}",
            "Цим підписом я підтверджую лише свою особу і не підписую жодного документа.",
        ];
    }

    /// <summary>
    /// The statement as a text file: what is signed into an ASiC-E container.
    /// </summary>
    /// <param name="challenge">The statement.</param>
    /// <returns>UTF-8 with <c>\n</c> between the lines; the same bytes for the same statement.</returns>
    public static byte[] EuropeanDataOf(ExternalChallenge challenge) => Encoding.UTF8.GetBytes(string.Join('\n', EuropeanLinesOf(challenge)));

    /// <summary>
    /// The statement as a sheet: what the report service makes the PDF of that is signed in PAdES.
    /// </summary>
    /// <param name="challenge">The statement.</param>
    /// <returns>The sheet.</returns>
    public static ReportPaper EuropeanPaperOf(ExternalChallenge challenge)
    {
        var lines = EuropeanLinesOf(challenge);
        var second = lines.IndexOf(string.Empty) + 1;
        List<ReportBlock> blocks =
        [
            .. lines.Take(second - 1).Skip(1).Select(static line => new ReportText(line)),
            new ReportHeading(lines[second]),
            .. lines.Skip(second + 1).Select(static line => new ReportText(line)),
        ];
        return new ReportPaper(lines[0], null, blocks);
    }

    /// <summary>
    /// The refusal of a token that proves nothing.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Invalid() => Error.Validation(Texts.T("Заява недійсна або застаріла. Підтвердьте особу ще раз."), InvalidCode);

    /// <summary>
    /// The statement, byte for byte what the browser shows and signs.
    /// </summary>
    /// <param name="challenge">What it is made of.</param>
    /// <returns>The text in UTF-8.</returns>
    public static byte[] DataOf(ExternalChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"""
            Заява особи, яку запросили підписати документ

            Кабінет: {TaxNumberChallenges.CabinetName}, {challenge.SiteUrl}
            Організація, яка надіслала запрошення: {challenge.Organization}
            Запрошення: {challenge.InvitationId:D}
            Я підтверджую, що це запрошення надіслано мені, а ключ, яким підписано цю заяву, належить мені.
            Одноразовий код: {challenge.Nonce}
            Час (UTC): {challenge.IssuedAt.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}
            Цим підписом я підтверджую лише свою особу і не підписую жодного документа.

            """);
        return Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Makes a statement.
    /// </summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="organization">The name of the organization that invited.</param>
    /// <returns>The token and what the statement is made of.</returns>
    public (string Token, ExternalChallenge Challenge) Issue(Guid invitationId, string organization)
    {
        var challenge = Begin(invitationId, organization);
        return (Seal(challenge), challenge);
    }

    /// <summary>
    /// Begins a statement that is not sealed yet: one signed as a file gets the file's format, length and digest first.
    /// </summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="organization">The organization that invites.</param>
    /// <returns>The statement.</returns>
    public ExternalChallenge Begin(Guid invitationId, string organization)
    {
        ArgumentNullException.ThrowIfNull(organization);

        // Whole seconds, as the statement writes them; a name in one line, so that it adds no line of its own.
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(time.GetUtcNow().ToUnixTimeSeconds());
        var name = string.Concat(organization.Select(static c => char.IsControl(c) ? ' ' : c));
        var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(NonceLength));
        return new ExternalChallenge(invitationId, name, email.Value.SiteUrl.TrimEnd('/'), nonce, issuedAt);
    }

    /// <summary>
    /// Seals a statement: the token the page sends back with the signature.
    /// </summary>
    /// <param name="challenge">The statement.</param>
    /// <returns>The token.</returns>
    public string Seal(ExternalChallenge challenge) => _protector.Protect(JsonSerializer.Serialize(challenge));

    /// <summary>
    /// Reads a token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>What its statement is made of, or <see langword="null"/> for one that is not in force.</returns>
    public ExternalChallenge? Read(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength)
        {
            return null;
        }

        try
        {
            var challenge = JsonSerializer.Deserialize<ExternalChallenge>(_protector.Unprotect(token));
            var now = time.GetUtcNow();
            return challenge is not null && challenge.IssuedAt <= now + ClockSkew && now < challenge.IssuedAt + LifetimeOf(challenge) ? challenge : null;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }
}
