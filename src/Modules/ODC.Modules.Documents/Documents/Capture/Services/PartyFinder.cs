using System.Text.RegularExpressions;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Finds the parties a text names: their codes by the check digits, and their names after a legal form. Which of them is the
/// organization itself, and which one the directory has, is asked elsewhere.
/// </summary>
internal static partial class PartyFinder
{
    /// <summary>
    /// How many lines above a code or a name may hold the role of its side.
    /// </summary>
    private const int RoleLines = 4;

    /// <summary>
    /// Finds the codes.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The codes in their order.</returns>
    public static IEnumerable<FoundCode> FindCodes(CaptureText text)
    {
        foreach (var line in text.Lines)
        {
            foreach (Match match in (text.IsRecognized ? MisreadCode() : Code()).Matches(line.Match))
            {
                var code = text.IsRecognized ? string.Concat(match.Value.Select(DigitOf)) : match.Value;
                var isPersonal = code.Length == TaxNumber.Length;
                if (isPersonal ? !TaxNumber.IsValid(code) : !EdrpouCode.IsValid(code))
                {
                    continue;
                }

                var before = line.Match[..match.Index];
                var isNamed = isPersonal ? PersonalLabel().IsMatch(before) : Label().IsMatch(before);
                yield return new FoundCode(code, isPersonal, isNamed, HasRole(text, line, match.Index), line, match.Index);
            }
        }
    }

    /// <summary>
    /// Finds the names.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The names in their order.</returns>
    public static IEnumerable<FoundName> FindNames(CaptureText text)
    {
        foreach (var line in text.Lines)
        {
            foreach (var match in Company().Matches(line.Match).Concat(Entrepreneur().Matches(line.Match)))
            {
                var name = match.Groups["name"];
                var whole = match.Groups["whole"];
                yield return new FoundName(
                    line.Text.Substring(whole.Index, whole.Length).Trim(),
                    line.Text.Substring(name.Index, name.Length).Trim(),
                    HasRole(text, line, whole.Index),
                    line,
                    whole.Index);
            }
        }
    }

    /// <summary>
    /// The digit a recognition took for a letter.
    /// </summary>
    /// <param name="character">A character of a code.</param>
    /// <returns>The digit.</returns>
    private static char DigitOf(char character) => character switch
    {
        'О' or 'O' => '0',
        'І' or 'I' or 'L' => '1',
        'З' => '3',
        'В' or 'B' => '8',
        _ => character,
    };

    /// <summary>
    /// Whether the role of a side stands before a place, on its line or on one of the lines above.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="line">The line.</param>
    /// <param name="start">The place.</param>
    /// <returns>Whether it does.</returns>
    private static bool HasRole(CaptureText text, CaptureLine line, int start)
    {
        if (Role().IsMatch(line.Match.AsSpan(0, start)))
        {
            return true;
        }

        for (var i = line.Index - 1; i >= Math.Max(0, line.Index - RoleLines); i--)
        {
            if (Role().IsMatch(text.Lines[i].Match))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Eight or ten digits alone.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<![\p{L}\d.,/-])(?:\d{10}|\d{8})(?![\p{L}\d]|[.,/-]\d)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Code();

    /// <summary>
    /// The same where a recognition may have taken digits for letters; at least four stay digits.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<![\p{L}\d.,/-])(?=(?:[ОOЗІILВB]*\d){4})(?:[\dОOЗІILВB]{10}|[\dОOЗІILВB]{8})(?![\p{L}\d]|[.,/-]\d)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex MisreadCode();

    /// <summary>
    /// The words for the code of a legal entity, before it.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?:ЄДРПОУ|(?<!\p{L})КОД(?!\p{L})|ІДЕНТИФІКАЦІЙН)[^\d]{0,40}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Label();

    /// <summary>
    /// The words for the taxpayer number of a person, before it.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?:РНОКПП|ДРФО|(?<!\p{L})ІПН(?!\p{L})|ПОДАТКОВ|ІДЕНТИФІКАЦІЙН)[^\d]{0,40}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex PersonalLabel();

    /// <summary>
    /// The role of a side.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:ПОСТАЧАЛЬНИК|ВИКОНАВЕЦЬ|ПРОДАВЕЦЬ|ОРЕНДОДАВЕЦЬ|ПІДРЯДНИК|ПОКУПЕЦЬ|ЗАМОВНИК|ПЛАТНИК|ОРЕНДАР)(?!\p{L})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Role();

    /// <summary>
    /// A company: its legal form and its name in quotation marks.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?<whole>(?:ТОВАРИСТВО З ОБМЕЖЕНОЮ ВІДПОВІДАЛЬНІСТЮ|(?:(?:ПРИВАТНЕ|ПУБЛІЧНЕ) )?АКЦІОНЕРНЕ ТОВАРИСТВО|(?:ПРИВАТНЕ|КОМУНАЛЬНЕ|ДЕРЖАВНЕ) ПІДПРИЄМСТВО|ТОВ|ПП|АТ|ПРАТ|ПАТ|КП|ДП) {0,3}[""«“„](?<name>[^""«»”“„]{2,150})[""»”“])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Company();

    /// <summary>
    /// An entrepreneur: the form and the name of the person.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?<whole>(?:ФОП|ФІЗИЧНА ОСОБА ?- ?ПІДПРИЄМЕЦЬ) {1,3}(?<name>\p{L}[\p{L}'-]{1,40}(?: (?!РНОКПП|ІПН|ЄДРПОУ|КОД(?!\p{L}))(?:\p{L}[\p{L}'-]{2,40}|\p{L}\.(?: ?\p{L}\.)?)){1,2}))", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Entrepreneur();
}
