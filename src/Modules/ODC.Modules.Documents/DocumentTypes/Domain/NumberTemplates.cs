using System.Globalization;
using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// The template of the registration numbers of a document type or a journal: a literal text with tokens in braces.
/// </summary>
public static class NumberTemplates
{
    /// <summary>
    /// Maximum length of a template.
    /// </summary>
    public const int MaxLength = 64;

    /// <summary>
    /// The template of the built-in types: <c>2026/000123</c>.
    /// </summary>
    public const string Default = "{yyyy}/{n}";

    /// <summary>
    /// The template a journal has until it is given another one: <c>IN-2026/000123</c>.
    /// </summary>
    public const string DefaultOfJournal = "{j}-{yyyy}/{n}";

    /// <summary>
    /// The counter, six digits at least.
    /// </summary>
    public const string Counter = "{n}";

    /// <summary>
    /// How many digits the counter has at least.
    /// </summary>
    public const int CounterDigits = 6;

    /// <summary>
    /// How long the suffix of the last annex is: <c>/20</c>. The index of a journal leaves room for it.
    /// </summary>
    private const int AnnexSuffix = 3;

    /// <summary>
    /// The code of the journal, in the templates of journals only.
    /// </summary>
    private const string JournalCode = "{j}";

    /// <summary>
    /// How many digits of the counter a template must leave room for: a busy organization passes a million in time.
    /// </summary>
    private const int LongestCounter = 7;

    /// <summary>
    /// The year of the registration, four digits.
    /// </summary>
    private const string Year = "{yyyy}";

    /// <summary>
    /// The last two digits of the year.
    /// </summary>
    private const string ShortYear = "{yy}";

    /// <summary>
    /// The month of the registration, two digits.
    /// </summary>
    private const string Month = "{mm}";

    /// <summary>
    /// The code of the type.
    /// </summary>
    private const string TypeCode = "{code}";

    /// <summary>
    /// The code of the unit the document belongs to.
    /// </summary>
    private const string UnitCode = "{unit}";

    /// <summary>
    /// Every token of a type.
    /// </summary>
    private static readonly string[] Tokens = [Counter, Year, ShortYear, Month, TypeCode, UnitCode];

    /// <summary>
    /// Every token of a journal.
    /// </summary>
    private static readonly string[] JournalTokens = [.. Tokens, JournalCode];

    /// <summary>
    /// Checks and normalizes a template.
    /// </summary>
    /// <param name="template">The template (blank: the default one).</param>
    /// <param name="hasOwnNumbers">Whether the type counts on its own, from one again every year: its number must name the year.</param>
    /// <returns>The template to keep.</returns>
    public static string Check(string? template, bool hasOwnNumbers)
        => Check(template, Default, hasOwnNumbers, Tokens);

    /// <summary>
    /// Checks and normalizes the template of a journal, which always counts on its own.
    /// </summary>
    /// <param name="template">The template (blank: <see cref="DefaultOfJournal"/>).</param>
    /// <returns>What the journal keeps.</returns>
    public static string CheckOfJournal(string? template) => Check(template, DefaultOfJournal, hasOwnNumbers: true, JournalTokens);

    /// <summary>
    /// Puts the code of a journal into its template; the rest reads like the template of a type.
    /// </summary>
    /// <param name="template">The template of the journal.</param>
    /// <param name="journalCode">Its code.</param>
    /// <returns>The template of the documents registered in it.</returns>
    public static string OfJournal(string template, string journalCode)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Replace(JournalCode, journalCode, StringComparison.Ordinal);
    }

    /// <summary>
    /// Everything of a number but the counter.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="typeCode">The code of the type.</param>
    /// <param name="unitCode">The code of the unit.</param>
    /// <param name="day">The Kyiv day of the registration.</param>
    /// <returns>What stands before and after the counter.</returns>
    public static (string Prefix, string Suffix) Around(string template, string typeCode, string unitCode, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(template);

        // The codes come last, and only letters, digits, «-» and «_» are in them: nothing of them is read as a token.
        var parts = template
            .Replace(Year, day.Year.ToString("D4", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace(ShortYear, (day.Year % 100).ToString("D2", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace(Month, day.Month.ToString("D2", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace(TypeCode, typeCode, StringComparison.Ordinal)
            .Replace(UnitCode, unitCode, StringComparison.Ordinal)
            .Split(Counter);
        return (parts[0], parts[1]);
    }

    /// <summary>
    /// Writes the counter.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>Six digits at least.</returns>
    public static string Write(long number) => number.ToString($"D{CounterDigits}", CultureInfo.InvariantCulture);

    /// <summary>
    /// Whether the numbers of a template fit a document, for a unit with this code.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="typeCode">The code of the type.</param>
    /// <param name="unitCode">The code of the unit (the longest one of the organization).</param>
    /// <returns>Whether they do.</returns>
    public static bool Fits(string template, string typeCode, string unitCode)
    {
        var (prefix, suffix) = Around(template, typeCode, unitCode, new DateOnly(2000, 1, 1));
        return prefix.Length + LongestCounter + suffix.Length <= Document.RegistrationNumberMaxLength;
    }

    /// <summary>
    /// Whether the indexes of a journal fit a document, and the numbers of its annexes after them.
    /// </summary>
    /// <param name="template">The template with the code of the journal in place (<see cref="OfJournal"/>).</param>
    /// <param name="typeCode">The longest code of a type.</param>
    /// <param name="unitCode">The longest code of a unit.</param>
    /// <returns>Whether all of them do.</returns>
    public static bool FitsWithAnnexes(string template, string typeCode, string unitCode)
    {
        var (prefix, suffix) = Around(template, typeCode, unitCode, new DateOnly(2000, 1, 1));
        return prefix.Length + LongestCounter + suffix.Length + AnnexSuffix <= Document.RegistrationNumberMaxLength;
    }

    /// <summary>
    /// The template with the code of its type in place: two types whose templates read the same give the same numbers.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="typeCode">The code of the type.</param>
    /// <returns>The template in upper case, since the codes differ in nothing but it.</returns>
    public static string Resolve(string template, string typeCode)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Replace(TypeCode, typeCode, StringComparison.Ordinal).ToUpperInvariant();
    }

    /// <summary>
    /// Checks and normalizes a template by the tokens it may have.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="fallback">What a blank one is.</param>
    /// <param name="hasOwnNumbers">Whether the counter begins again every year.</param>
    /// <param name="tokens">The tokens.</param>
    /// <returns>The normalized text.</returns>
    private static string Check(string? template, string fallback, bool hasOwnNumbers, string[] tokens)
    {
        var text = Guard.OptionalText(template, MaxLength, "Шаблон номера") ?? fallback;
        var literal = tokens.Aggregate(text, static (rest, token) => rest.Replace(token, string.Empty, StringComparison.Ordinal));
        if (literal.AsSpan().IndexOfAny('{', '}') >= 0)
        {
            throw new DomainException(Texts.T("Шаблон номера містить невідому позначку. Дозволені: {0}.", string.Join(", ", tokens)));
        }

        if (literal.Any(char.IsControl))
        {
            throw new DomainException(Texts.T("Шаблон номера має бути одним рядком."));
        }

        // The counter stands in the number once, so what is around it tells the numbers of one template apart.
        if (text.Split(Counter).Length != 2)
        {
            throw new DomainException(Texts.T("Шаблон номера має містити позначку {0} рівно один раз.", Counter));
        }

        if (hasOwnNumbers && !text.Contains(Year, StringComparison.Ordinal) && !text.Contains(ShortYear, StringComparison.Ordinal))
        {
            throw new DomainException(Texts.T("Власна нумерація щороку починається з одиниці, тому шаблон має містити рік: {0} або {1}.", Year, ShortYear));
        }

        return text;
    }
}
