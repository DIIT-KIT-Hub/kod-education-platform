using System.Globalization;
using System.Text;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Annulment.Services;

/// <summary>
/// Writes the act the parties sign: plain Ukrainian text, whatever the language of the interface, whose bytes depend on
/// nothing but what is given here.
/// </summary>
internal static class AnnulmentStatement
{
    /// <summary>
    /// The heading, which begins the title of the act too.
    /// </summary>
    private const string Heading = "Акт про анулювання документа";

    /// <summary>
    /// The title of the act of a document: with its number, or its title when it has none.
    /// </summary>
    /// <param name="original">The document.</param>
    /// <returns>The title.</returns>
    public static string TitleOf(Document original)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.RegistrationNumber is { } number)
        {
            return $"{Heading} № {number}";
        }

        var room = Document.TitleMaxLength - Heading.Length - 3;
        var title = OneLine(original.Title);
        return $"{Heading} «{(title.Length <= room ? title : string.Concat(title.AsSpan(0, room - 1), "…"))}»";
    }

    /// <summary>
    /// Writes the act.
    /// </summary>
    /// <param name="organizationName">The organization's name.</param>
    /// <param name="package">The document with its annexes, the people of its route and its signatures.</param>
    /// <param name="reason">Why it is annulled.</param>
    /// <param name="moment">The moment the act is made.</param>
    /// <returns>The text in UTF-8, with <c>\n</c> at the ends of its lines.</returns>
    public static byte[] Write(string organizationName, DocumentPackage package, string reason, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(organizationName);
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(reason);
        var original = package.Main;
        var isSigned = original.Status == DocumentStatus.Signed;
        List<string> lines =
        [
            Heading,
            string.Empty,
            $"Організація: {OneLine(organizationName)}",
            $"Документ: {NameOf(original)}",
            $"Дата документа: {Day(original.RegisteredOn ?? DeadlineRules.DayOf(original.CreatedAt))}",
            $"SHA-256 файлу документа: {original.File.Sha256}",
        ];
        if (original.AnnexCount > 0)
        {
            lines.Add("Додатки до документа, які анулюють разом із ним:");
            lines.AddRange(package.Annexes.Select(static (annex, index) => $"{Number(index)}. {NameOf(annex)}, SHA-256 файлу: {annex.File.Sha256}"));
        }

        lines.Add(string.Empty);
        lines.Add(isSigned ? "Документ підписали:" : "Документ погодили:");
        lines.AddRange((isSigned ? SignersOf(original) : ApproversOf(original)).Select(static (line, index) => $"{Number(index)}. {line}"));
        lines.AddRange(
        [
            string.Empty,
            "Причина анулювання:",
            reason.Trim().ReplaceLineEndings("\n"),
            string.Empty,
            $"Дата складання акта: {Day(DeadlineRules.DayOf(moment))}",
            string.Empty,
            isSigned
                ? "Сторони погоджуються вважати документ анульованим з моменту, коли останній із них підпише цей акт."
                : "Сторони погоджуються вважати документ анульованим з моменту, коли останній із них погодить цей акт.",
        ]);
        return Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n");
    }

    /// <summary>
    /// The people who signed the document with the days of their signatures.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>A line for each.</returns>
    private static IEnumerable<string> SignersOf(Document document)
        => document.Signatures
            .OrderBy(static s => s.SignedAt)
            .ThenBy(static s => s.Id)
            .Select(static s => LineOf(s.SignerName, s.ActedForUser?.FullName, s.SignedAt));

    /// <summary>
    /// The people who approved the document with the days of their approvals.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>A line for each.</returns>
    private static IEnumerable<string> ApproversOf(Document document)
        => document.Signers
            .Where(static s => s is { Role: ParticipantRole.Approve, Status: SignerStatus.Approved, DecidedAt: not null })
            .OrderBy(static s => s.DecidedAt)
            .ThenBy(static s => s.Order)
            .Select(static s => s.ActedBy is { } substitute
                ? LineOf(substitute.FullName, s.User!.FullName, s.DecidedAt!.Value)
                : LineOf(s.User!.FullName, null, s.DecidedAt!.Value));

    /// <summary>
    /// A person who decided on the document.
    /// </summary>
    /// <param name="name">Their name.</param>
    /// <param name="absent">The person they stood in for, if anybody.</param>
    /// <param name="moment">When they decided.</param>
    /// <returns>The line.</returns>
    private static string LineOf(string name, string? absent, DateTimeOffset moment)
        => absent is null
            ? $"{OneLine(name)}, {Day(DeadlineRules.DayOf(moment))}"
            : $"{OneLine(name)} (заміщення: {OneLine(absent)}), {Day(DeadlineRules.DayOf(moment))}";

    /// <summary>
    /// A document by its number and title.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The name.</returns>
    private static string NameOf(Document document)
        => document.RegistrationNumber is { } number ? $"№ {number} «{OneLine(document.Title)}»" : $"«{OneLine(document.Title)}» (без реєстраційного номера)";

    /// <summary>
    /// A day the way Ukrainian documents write it.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text.</returns>
    private static string Day(DateOnly day) => day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// The number of a line of a list.
    /// </summary>
    /// <param name="index">Its zero-based place.</param>
    /// <returns>The number.</returns>
    private static string Number(int index) => (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Keeps a value on one line, so nothing entered elsewhere looks like another line of the act.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value with every run of white space and control characters as one space.</returns>
    private static string OneLine(string value)
        => string.Join(' ', string.Concat(value.Select(static c => char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
