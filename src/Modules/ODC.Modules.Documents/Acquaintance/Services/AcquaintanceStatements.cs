using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// The statements people sign when a round asks for a signed acknowledgement. The person signs a readable text that names
/// the cabinet, the document with its digest, its annexes, the round, themselves and the moment, and says that it is no signature of
/// the document. The text travels in an opaque token (Data Protection, a purpose of its own) that names the person and their
/// place in the round, so the server keeps nothing until the signature comes back and compares it with the very bytes it
/// made. A token lives <see cref="Lifetime"/> on the application's clock.
/// </summary>
/// <param name="dataProtection">The Data Protection provider.</param>
/// <param name="emailOptions">The e-mail settings (the public address of the cabinet).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AcquaintanceStatements(IDataProtectionProvider dataProtection, IOptions<EmailOptions> emailOptions, TimeProvider timeProvider)
{
    /// <summary>
    /// The Data Protection purpose of the tokens.
    /// </summary>
    public const string Purpose = "ODC.Documents.AcquaintanceStatement.v1";

    /// <summary>
    /// The error code of a statement that is changed, expired or somebody else's.
    /// </summary>
    public const string InvalidCode = "acquaintance_statement_invalid";

    /// <summary>
    /// The longest token read: the longest title and every annex a document may have, with room.
    /// </summary>
    public const int MaxTokenLength = 32 * 1024;

    /// <summary>
    /// The version of the token's layout.
    /// </summary>
    private const byte Version = 1;

    /// <summary>
    /// The length of the token's plain text before the statement: the version, the person, their place, the moment and the
    /// digest.
    /// </summary>
    private const int FixedLength = 1 + 16 + 16 + sizeof(long) + AcquaintanceEntry.Sha256Length;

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
    public static Error Invalid() => Error.Validation(Texts.T("Заява про ознайомлення недійсна або застаріла. Підпишіть ще раз."), InvalidCode);

    /// <summary>
    /// Makes a statement.
    /// </summary>
    /// <param name="entry">The person's place in the round, with their profile.</param>
    /// <param name="round">The round.</param>
    /// <param name="document">The document.</param>
    /// <param name="annexes">Its annexes in their order.</param>
    /// <returns>The token and the statement it carries.</returns>
    public (string Token, StatementToSign Statement) Issue(AcquaintanceEntry entry, AcquaintanceRound round, Document document, IReadOnlyList<Document> annexes)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(round);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(annexes);

        // Whole seconds: the statement names the moment to the second.
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().ToUnixTimeSeconds());
        var text = Encoding.UTF8.GetBytes(Write(entry, round, document, annexes, issuedAt));
        var statement = new StatementToSign(entry.MemberId, entry.Id, document.File.Sha256, issuedAt, text);

        var payload = new byte[FixedLength + text.Length];
        payload[0] = Version;
        statement.UserId.TryWriteBytes(payload.AsSpan(1, 16));
        statement.EntryId.TryWriteBytes(payload.AsSpan(17, 16));
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(33, sizeof(long)), issuedAt.ToUnixTimeSeconds());
        Encoding.ASCII.GetBytes(statement.FileSha256, payload.AsSpan(41, AcquaintanceEntry.Sha256Length));
        text.CopyTo(payload.AsSpan(FixedLength));
        return (WebEncoders.Base64UrlEncode(_protector.Protect(payload)), statement);
    }

    /// <summary>
    /// Reads a token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The statement while it may be signed, else <see langword="null"/>.</returns>
    public StatementToSign? Read(string? token)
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

        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(33, sizeof(long))));
        var now = timeProvider.GetUtcNow();
        if (issuedAt > now + ClockSkew || now >= issuedAt + Lifetime)
        {
            return null;
        }

        return new StatementToSign(
            new Guid(payload.AsSpan(1, 16)),
            new Guid(payload.AsSpan(17, 16)),
            Encoding.ASCII.GetString(payload.AsSpan(41, AcquaintanceEntry.Sha256Length)),
            issuedAt,
            payload.AsSpan(FixedLength).ToArray());
    }

    /// <summary>
    /// Names a document by its number, or says that a journal has not taken it yet.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The number as the statement writes it.</returns>
    private static string NumberOf(Document document)
        => document.RegistrationNumber is { } number ? $"№ {OneLine(number)}" : "без номера";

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
    /// Writes the text of a statement. It is always Ukrainian, like every evidence of the cabinet.
    /// </summary>
    /// <param name="entry">The person's place in the round.</param>
    /// <param name="round">The round.</param>
    /// <param name="document">The document.</param>
    /// <param name="annexes">Its annexes.</param>
    /// <param name="issuedAt">The moment.</param>
    /// <returns>The text, its lines ended by a line feed.</returns>
    private string Write(AcquaintanceEntry entry, AcquaintanceRound round, Document document, IReadOnlyList<Document> annexes, DateTimeOffset issuedAt)
    {
        var text = new StringBuilder();
        text.Append("Заява про ознайомлення з документом\n\n");
        Line($"Кабінет: {TaxNumberChallenges.CabinetName}, {emailOptions.Value.SiteUrl.TrimEnd('/')}");
        Line($"Документ: {NumberOf(document)} «{OneLine(document.Title)}»");
        Line($"SHA-256 файлу документа: {document.File.Sha256}");
        foreach (var annex in annexes)
        {
            Line($"Додаток {NumberOf(annex)}, SHA-256 файлу: {annex.File.Sha256}");
        }

        Line($"Ознайомлення: {round.Id:D}, розпочато {round.StartedAt.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}");
        Line($"Працівник: {OneLine(entry.Member?.FullName ?? string.Empty)} (ідентифікатор {entry.MemberId:D})");
        Line($"Час (UTC): {issuedAt.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}");
        text.Append("Я підтверджую, що ознайомлений (ознайомлена) з цим документом.\n");
        text.Append("Цей підпис засвідчує лише ознайомлення: він не є підписом самого документа і не додається до його підписів.\n");
        return text.ToString();

        void Line(FormattableString line) => text.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');
    }
}
