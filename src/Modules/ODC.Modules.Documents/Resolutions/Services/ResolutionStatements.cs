using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// The statements the authors of resolutions sign. The author signs a readable text that names the cabinet, the document
/// with its digest, the resolution whole — what is asked, of whom and by when —, themselves, a code used once and the
/// moment, and says that it is no signature of the document. The text travels in an opaque token (Data Protection, a purpose
/// of its own) that names the person, the resolution and its wording, so the server keeps nothing until the signature comes
/// back and compares it with the very bytes it made. A token lives <see cref="Lifetime"/> on the application's clock, and a
/// wording is signed once, so a token proves nothing twice.
/// </summary>
/// <param name="dataProtection">The Data Protection provider.</param>
/// <param name="emailOptions">The e-mail settings (the public address of the cabinet).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ResolutionStatements(IDataProtectionProvider dataProtection, IOptions<EmailOptions> emailOptions, TimeProvider timeProvider)
{
    /// <summary>
    /// The Data Protection purpose of the tokens.
    /// </summary>
    public const string Purpose = "ODC.Documents.ResolutionStatement.v1";

    /// <summary>
    /// The error code of a statement that is changed, expired, somebody else's or about another resolution.
    /// </summary>
    public const string InvalidCode = "resolution_statement_invalid";

    /// <summary>
    /// The longest token read: the longest text and title and every person a resolution may name, with room.
    /// </summary>
    public const int MaxTokenLength = 64 * 1024;

    /// <summary>
    /// The version of the token's layout.
    /// </summary>
    private const byte Version = 1;

    /// <summary>
    /// The length of a SHA-256 in hexadecimal digits.
    /// </summary>
    private const int Sha256Length = 64;

    /// <summary>
    /// Where the wording stands in the token's plain text: after the version, the person and the resolution.
    /// </summary>
    private const int WordingAt = 1 + 16 + 16;

    /// <summary>
    /// Where the moment stands.
    /// </summary>
    private const int MomentAt = WordingAt + sizeof(int);

    /// <summary>
    /// Where the digest of the document's file stands.
    /// </summary>
    private const int DigestAt = MomentAt + sizeof(long);

    /// <summary>
    /// The length of the token's plain text before the statement.
    /// </summary>
    private const int FixedLength = DigestAt + Sha256Length;

    /// <summary>
    /// How many random bytes the code used once has.
    /// </summary>
    private const int NonceLength = 32;

    /// <summary>
    /// How far in the future a token's moment may lie (another server's clock).
    /// </summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The protector of the tokens.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Gets how long a statement may be signed.
    /// </summary>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The refusal of a statement that proves nothing.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Invalid() => Error.Validation(Texts.T("Заява до доручення недійсна або застаріла. Підпишіть ще раз."), InvalidCode);

    /// <summary>
    /// Makes a statement.
    /// </summary>
    /// <param name="resolution">The resolution with its people.</param>
    /// <param name="document">The document.</param>
    /// <param name="names">The full names of the author and the people.</param>
    /// <returns>The token and the statement it carries.</returns>
    public (string Token, ResolutionToSign Statement) Issue(Resolution resolution, Document document, IReadOnlyDictionary<Guid, string> names)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(names);

        // Whole seconds: the statement names the moment to the second.
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().ToUnixTimeSeconds());
        var text = Encoding.UTF8.GetBytes(Write(resolution, document, names, issuedAt));
        var statement = new ResolutionToSign(resolution.AuthorId, resolution.Id, resolution.Wording, document.File.Sha256, issuedAt, text);

        var payload = new byte[FixedLength + text.Length];
        payload[0] = Version;
        statement.UserId.TryWriteBytes(payload.AsSpan(1, 16));
        statement.ResolutionId.TryWriteBytes(payload.AsSpan(17, 16));
        BinaryPrimitives.WriteInt32BigEndian(payload.AsSpan(WordingAt, sizeof(int)), statement.Wording);
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(MomentAt, sizeof(long)), issuedAt.ToUnixTimeSeconds());
        Encoding.ASCII.GetBytes(statement.FileSha256, payload.AsSpan(DigestAt, Sha256Length));
        text.CopyTo(payload.AsSpan(FixedLength));
        return (WebEncoders.Base64UrlEncode(_protector.Protect(payload)), statement);
    }

    /// <summary>
    /// Reads a token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The statement while it may be signed, else <see langword="null"/>.</returns>
    public ResolutionToSign? Read(string? token)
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

        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(MomentAt, sizeof(long))));
        var now = timeProvider.GetUtcNow();
        if (issuedAt > now + ClockSkew || now >= issuedAt + Lifetime)
        {
            return null;
        }

        return new ResolutionToSign(
            new Guid(payload.AsSpan(1, 16)),
            new Guid(payload.AsSpan(17, 16)),
            BinaryPrimitives.ReadInt32BigEndian(payload.AsSpan(WordingAt, sizeof(int))),
            Encoding.ASCII.GetString(payload.AsSpan(DigestAt, Sha256Length)),
            issuedAt,
            payload.AsSpan(FixedLength).ToArray());
    }

    /// <summary>
    /// Puts a text a person typed on one line, so that it cannot add lines of its own to the statement.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The text on one line.</returns>
    private static string OneLine(string value)
    {
        var characters = value.Select(static c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c).ToArray();
        return new string(characters);
    }

    /// <summary>
    /// Quotes the text of the resolution: every line of it begins with a mark no line of the statement's own begins with.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The lines.</returns>
    private static IEnumerable<string> Quote(string value)
        => value.ReplaceLineEndings("\n").Split('\n').Select(static line => $"> {OneLine(line)}");

    /// <summary>
    /// Names what is asked of a person. A statement is always Ukrainian, like every evidence of the cabinet.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The words.</returns>
    private static string NameOf(ResolutionPart part) => part switch
    {
        ResolutionPart.Responsible => "відповідальна людина",
        ResolutionPart.CoExecutor => "співвиконавець",
        _ => "до відома",
    };

    /// <summary>
    /// Writes the text of a statement.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <param name="document">The document.</param>
    /// <param name="names">The names of the people.</param>
    /// <param name="issuedAt">The moment.</param>
    /// <returns>The text, its lines ended by a line feed.</returns>
    private string Write(Resolution resolution, Document document, IReadOnlyDictionary<Guid, string> names, DateTimeOffset issuedAt)
    {
        var text = new StringBuilder();
        var number = document.RegistrationNumber is { } registered ? $"№ {OneLine(registered)}" : "без номера";
        text.Append("Доручення до документа\n\n");
        Line($"Кабінет: {TaxNumberChallenges.CabinetName}, {emailOptions.Value.SiteUrl.TrimEnd('/')}");
        Line($"Документ: {number} «{OneLine(document.Title)}» (ідентифікатор {document.Id:D})");
        Line($"SHA-256 файлу документа: {document.File.Sha256}");
        Line($"Доручення: {resolution.Id:D}");
        Line($"Автор доручення: {PersonOf(resolution.AuthorId)}");
        text.Append("Текст доручення:\n");
        foreach (var line in Quote(resolution.Text))
        {
            text.Append(line).Append('\n');
        }

        text.Append("Виконавці:\n");
        foreach (var assignee in resolution.Assignees.OrderBy(static a => a.Part).ThenBy(static a => a.UserId))
        {
            Line($"- {PersonOf(assignee.UserId)}: {NameOf(assignee.Part)}");
        }

        if (resolution.DueOn is { } dueOn)
        {
            Line($"Строк виконання: {dueOn:yyyy-MM-dd} (за київським часом)");
        }
        else
        {
            text.Append("Строк виконання: не встановлено\n");
        }

        Line($"Одноразовий код: {Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(NonceLength))}");
        Line($"Час (UTC): {issuedAt.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}");
        text.Append("Я даю це доручення.\n");
        text.Append("Цей підпис засвідчує лише доручення: він не є підписом самого документа і не додається до його підписів.\n");
        return text.ToString();

        void Line(FormattableString line) => text.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');

        string PersonOf(Guid id) => $"{OneLine(names.GetValueOrDefault(id) ?? string.Empty)} (ідентифікатор {id:D})";
    }
}
