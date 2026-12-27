using System.Text.RegularExpressions;
using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Looks for the requisites of a type in a text. The answer is only whether the text has something of the kind.
/// </summary>
internal static partial class RequisiteChecks
{
    /// <summary>
    /// How many of the last lines hold the signature.
    /// </summary>
    private const int SignatureLines = 30;

    /// <summary>
    /// Looks for them.
    /// </summary>
    /// <param name="text">The text, or <see langword="null"/> when there is none to rely on: then nothing is checked.</param>
    /// <param name="type">The type, whose signs tell its name.</param>
    /// <param name="requisites">What to look for.</param>
    /// <returns>The outcome of each, in the same order.</returns>
    public static IReadOnlyList<(Requisite Requisite, RequisiteOutcome Outcome)> Check(CaptureText? text, KnownType type, IReadOnlyList<Requisite> requisites)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(requisites);
        return [.. requisites.Select(r => (r, text is null || r == Requisite.Operation ? RequisiteOutcome.NotChecked : Outcome(Has(text, type, r))))];
    }

    /// <summary>
    /// The outcome of a look.
    /// </summary>
    /// <param name="isFound">Whether something was found.</param>
    /// <returns>The outcome.</returns>
    private static RequisiteOutcome Outcome(bool isFound) => isFound ? RequisiteOutcome.Found : RequisiteOutcome.NotFoundInText;

    /// <summary>
    /// Whether a text has a requisite.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="type">The type.</param>
    /// <param name="requisite">The requisite.</param>
    /// <returns>Whether it has.</returns>
    private static bool Has(CaptureText text, KnownType type, Requisite requisite) => requisite switch
    {
        Requisite.Title => TypeClassifier.NamesType(text, type),
        Requisite.Number => NumberFinder.Find(text).Any(),
        Requisite.Date => DateFinder.Find(text, [.. NumberFinder.Find(text)], latest: null).Any(),
        Requisite.Company => CountParties(text) > 0,
        Requisite.BothParties => CountParties(text) > 1,
        Requisite.Supplier => Supplier().IsMatch(text.All) && CountParties(text) > 0,
        Requisite.Iban => IbanFinder.Find(text).Any(),
        Requisite.Amount => HasAmount(text),
        Requisite.AmountOrQuantity => HasAmount(text) || Quantity().IsMatch(text.All),
        Requisite.Term => Term().IsMatch(text.All),
        Requisite.Heading => text.Lines.Any(static l => l.IsTitle && l.Match.StartsWith("ПРО ", StringComparison.Ordinal)),
        Requisite.Addressee => Addressee().IsMatch(text.Title),
        Requisite.SignerPosition => End(text).Any(static l => Position().IsMatch(l.Match)),
        Requisite.SignerName => End(text).Any(static l => Name().IsMatch(l.Text)),
        _ => false,
    };

    /// <summary>
    /// The lines the signature stands on.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The last lines.</returns>
    private static IEnumerable<CaptureLine> End(CaptureText text) => text.Lines.TakeLast(SignatureLines);

    /// <summary>
    /// Whether a text names a whole amount.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it does.</returns>
    private static bool HasAmount(CaptureText text) => AmountFinder.Find(text).Any(static f => f.Field == CapturedField.Amount) || AmountInWords.Find(text).Count > 0;

    /// <summary>
    /// How many parties a text names, by their codes or by their names, the organization itself too.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The greater of the two numbers: the codes and the names are of the same parties.</returns>
    private static int CountParties(CaptureText text)
        => Math.Max(
            PartyFinder.FindCodes(text).Where(static c => c.IsNamed).Select(static c => c.Code).Distinct(StringComparer.Ordinal).Count(),
            PartyFinder.FindNames(text).Select(static n => CaptureText.Normalize(n.Name)).Distinct(StringComparer.Ordinal).Count());

    /// <summary>
    /// The words for the side that supplies.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:ПОСТАЧАЛЬНИК|ВИКОНАВЕЦЬ|ПРОДАВЕЦЬ|ОДЕРЖУВАЧ|ОТРИМУВАЧ)(?!\p{L})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Supplier();

    /// <summary>
    /// The words for a quantity.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:КІЛЬКІСТЬ|К-СТЬ|КІЛ-ТЬ|ОБСЯГ)(?!\p{L})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Quantity();

    /// <summary>
    /// The words for how long a contract is in force.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:СТРОК|ТЕРМІН|ДІЄ ДО|ДІЄ З|НАБИРАЄ ЧИННОСТІ|НАБУВАЄ ЧИННОСТІ)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Term();

    /// <summary>
    /// To whom a letter is written: a position or an organization in the dative, or an address.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:(?:ДИ)?РЕКТОР(?:У|ОВІ|ЦІ)|КЕРІВНИ(?:КУ|КОВІ|ЦІ)|НАЧАЛЬНИ(?:КУ|КОВІ|ЦІ)|ГОЛОВІ|МІНІСТР(?:У|ОВІ)|МІНІСТЕРСТВУ|ДЕПАРТАМЕНТУ|УПРАВЛІННЮ|ТОВАРИСТВУ|ПІДПРИЄМСТВУ|ШАНОВН(?:ИЙ|А|І))(?!\p{L})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Addressee();

    /// <summary>
    /// The positions documents are signed by.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:ДИРЕКТОР|КЕРІВНИК|НАЧАЛЬНИК|ГОЛОВА|БУХГАЛТЕР|РЕКТОР|ПРОРЕКТОР|ЗАСТУПНИК|ЗАСТУПНИЦЯ|ЗАВІДУВАЧ|МЕНЕДЖЕР|МІНІСТР|СЕКРЕТАР|ПІДПРИЄМЕЦЬ|КЕРУЮЧИЙ)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Position();

    /// <summary>
    /// The name of a person: initials with a surname, or a name with a surname in capitals.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})\p{Lu}\. ?(?:\p{Lu}\. ?)?\p{Lu}[\p{L}'-]{2,}|(?<!\p{L})\p{Lu}[\p{Ll}'-]+ \p{Lu}[\p{Lu}'-]{2,}(?!\p{L})|(?<!\p{L})\p{Lu}[\p{Ll}'-]{2,} \p{Lu}\. ?\p{Lu}\.", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Name();
}
