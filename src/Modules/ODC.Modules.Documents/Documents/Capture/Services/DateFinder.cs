using System.Globalization;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Finds the day of a document: the day comes first, then the month and the year, and a day no calendar has is none. The
/// days a text names for another reason (of a contract, of a term, of a birth) are left out.
/// </summary>
internal static partial class DateFinder
{
    /// <summary>
    /// The earliest year a document may have.
    /// </summary>
    private const int FirstYear = 1991;

    /// <summary>
    /// The latest year a document may have.
    /// </summary>
    private const int LastYear = 2100;

    /// <summary>
    /// The months as a date names them.
    /// </summary>
    private static readonly string[] Months = ["СІЧНЯ", "ЛЮТОГО", "БЕРЕЗНЯ", "КВІТНЯ", "ТРАВНЯ", "ЧЕРВНЯ", "ЛИПНЯ", "СЕРПНЯ", "ВЕРЕСНЯ", "ЖОВТНЯ", "ЛИСТОПАДА", "ГРУДНЯ"];

    /// <summary>
    /// Finds the days that may be the document's.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="numbers">The numbers found, the strongest first.</param>
    /// <param name="latest">The latest day the document may have, if any.</param>
    /// <returns>The days.</returns>
    public static IEnumerable<Finding> Find(CaptureText text, IReadOnlyList<Finding> numbers, DateOnly? latest)
    {
        var numbered = numbers.Count > 0 ? numbers[0].Line.Index : -1;
        foreach (var line in text.Lines)
        {
            var after = 0;
            foreach (var date in On(line))
            {
                var before = line.Match[after..date.Start];
                after = date.Start + date.Length;
                if (date.Day > latest || Other().IsMatch(before) || Judge(line, before, numbered) is not { } judged)
                {
                    continue;
                }

                yield return new Finding(
                    CapturedField.Date,
                    date.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    judged.Level,
                    judged.Rank,
                    [judged.Reason],
                    line,
                    date.Start,
                    date.Length);
            }
        }
    }

    /// <summary>
    /// The days written on a line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The days in their order.</returns>
    public static IReadOnlyList<FoundDate> On(CaptureLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var found = new List<FoundDate>();
        foreach (Match match in Written().Matches(line.Match))
        {
            var month = match.Groups["word"] is { Success: true } word ? Array.IndexOf(Months, word.Value) + 1 : Number(match.Groups["m"]);
            var year = Number(match.Groups["y"]);
            year += match.Groups["y"].Length == 2 ? 2000 : 0;
            var day = Number(match.Groups["d"]);
            if (year is >= FirstYear and <= LastYear && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month))
            {
                found.Add(new FoundDate(new DateOnly(year, month, day), match.Index, match.Length));
            }
        }

        return found;
    }

    /// <summary>
    /// How much speaks for a day.
    /// </summary>
    /// <param name="line">Its line.</param>
    /// <param name="before">What stands before it, after an earlier date of the line.</param>
    /// <param name="numbered">The line of the document's number.</param>
    /// <returns>The level, the rank and the reason; <see langword="null"/> when nothing does.</returns>
    private static (CaptureLevel Level, int Rank, CaptureReason Reason)? Judge(CaptureLine line, string before, int numbered)
    {
        if (line.Index == numbered)
        {
            return (CaptureLevel.Check, 0, CaptureReason.OnLineOfNumber);
        }

        if (Label().IsMatch(before) || (line.IsTitle && Since().IsMatch(before)))
        {
            return (CaptureLevel.Check, 1, CaptureReason.NextToLabel);
        }

        return line.IsTitle ? (CaptureLevel.Possible, 2, CaptureReason.AtTop) : null;
    }

    /// <summary>
    /// The number of a group.
    /// </summary>
    /// <param name="group">The group, digits alone.</param>
    /// <returns>The number.</returns>
    private static int Number(Group group) => int.Parse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>
    /// A day in any of its written forms.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<![\d./-])(?:(?<d>[0-9]{1,2})\.(?<m>[0-9]{1,2})\.(?<y>[0-9]{4}|[0-9]{2})(?!\.?\d)|(?<d>[0-9]{1,2})/(?<m>[0-9]{1,2})/(?<y>[0-9]{4})(?![\d/])|(?<y>[0-9]{4})-(?<m>[0-9]{2})-(?<d>[0-9]{2})(?![\d-])|(?<d>[0-9]{1,2}) ?[""»”'“]{0,2} {0,3}(?<word>СІЧНЯ|ЛЮТОГО|БЕРЕЗНЯ|КВІТНЯ|ТРАВНЯ|ЧЕРВНЯ|ЛИПНЯ|СЕРПНЯ|ВЕРЕСНЯ|ЖОВТНЯ|ЛИСТОПАДА|ГРУДНЯ) {1,3}(?<y>[0-9]{4})(?!\d))", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Written();

    /// <summary>
    /// What says that the next day is not the day of the document.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"ДОГОВОР|КОНТРАКТУ|НАКАЗУ|РАХУНКУ|РАХУНКА|НА {0,3}№|СТРОК|ТЕРМІН|ДІЙСН|НАРОДЖ|СТАНОМ|ПЕРІОД|СПЛАТИ|ОПЛАТИ|ДОВІРЕН|(?<!\p{L})(?:ДО|ПО|З|ІЗ) {0,3}[""«“]?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Other();

    /// <summary>
    /// The word that names the day.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:ДАТА|СКЛАДЕНО)(?: СКЛАДАННЯ| ДОКУМЕНТА)?[ :]{0,5}[""«“]?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Label();

    /// <summary>
    /// The word before the day of a numbered document.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})ВІД {0,3}[""«“]?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Since();
}
