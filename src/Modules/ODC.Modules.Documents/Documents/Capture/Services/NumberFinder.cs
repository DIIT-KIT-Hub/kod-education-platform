using System.Text.RegularExpressions;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Finds the number a file gives the document: beside its name, beside the word "вих." or with a day among the first lines.
/// The number of a contract an act names, the number a letter answers, a telephone, an account or a code is not it.
/// </summary>
internal static partial class NumberFinder
{
    /// <summary>
    /// From how many digits on a number without any letter is an account.
    /// </summary>
    private const int AccountDigits = 14;

    /// <summary>
    /// Finds the numbers that may be the document's.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The numbers.</returns>
    public static IEnumerable<Finding> Find(CaptureText text)
    {
        var titles = 0;
        foreach (var line in text.Lines)
        {
            var hasDate = DateFinder.On(line).Count > 0;
            if (line.IsTitle && Titled().Match(line.Match) is { Success: true } titled && !Foreign().IsMatch(titled.Groups["gap"].ValueSpan))
            {
                IReadOnlyList<CaptureReason> reasons = hasDate ? [CaptureReason.NextToTitle, CaptureReason.NextToDate] : [CaptureReason.NextToTitle];
                if (Make(line, titled.Groups["n"], CaptureLevel.Check, Math.Min(titles, 1), reasons) is { } beside)
                {
                    titles++;
                    yield return beside;
                }
            }
            else if (Outgoing().Match(line.Match) is { Success: true } outgoing && Make(line, outgoing.Groups["n"], CaptureLevel.Check, 0, [CaptureReason.NextToLabel]) is { } labelled)
            {
                yield return labelled;
            }
            else if (line.IsTitle && Bare().Match(line.Match) is { Success: true } bare && !Foreign().IsMatch(line.Match.AsSpan(0, bare.Index)))
            {
                // "26.12.2026  № 45-ОД" under the name of an order; without a day on its line it is only a number at the top.
                var found = hasDate
                    ? Make(line, bare.Groups["n"], CaptureLevel.Check, 2, [CaptureReason.NextToDate, CaptureReason.AtTop])
                    : Make(line, bare.Groups["n"], CaptureLevel.Possible, 3, [CaptureReason.AtTop]);
                if (found is not null)
                {
                    yield return found;
                }
            }
        }
    }

    /// <summary>
    /// Finds the document a letter answers.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>What the letter says of it.</returns>
    public static IEnumerable<LetterReference> FindReferences(CaptureText text)
    {
        foreach (var line in text.Lines.Where(static l => l.IsTitle))
        {
            var match = Answered().Match(line.Match);
            if (match.Success
                && Make(line, match.Groups["n"], CaptureLevel.Check, 0, [CaptureReason.InRegister]) is { } index
                && DateFinder.On(line).FirstOrDefault(d => d.Start > index.Start) is { } date)
            {
                yield return new LetterReference(index.Value, date.Day, line, index.Start, index.Length);
            }
        }
    }

    /// <summary>
    /// Makes a finding of what may be a number.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="group">What was taken for the number.</param>
    /// <param name="level">The level.</param>
    /// <param name="rank">The rank.</param>
    /// <param name="reasons">The reasons.</param>
    /// <returns>The finding, or <see langword="null"/> for what is no number of a document.</returns>
    private static Finding? Make(CaptureLine line, Group group, CaptureLevel level, int rank, IReadOnlyList<CaptureReason> reasons)
    {
        var length = group.ValueSpan.TrimEnd("./-").Length;
        var value = line.Text.Substring(group.Index, length);
        return IsNumber(value) && !DateFinder.On(line).Any(d => d.Start <= group.Index && d.Start + d.Length >= group.Index + length)
            ? new Finding(CapturedField.Number, value, level, rank, reasons, line, group.Index, length)
            : null;
    }

    /// <summary>
    /// Whether a text may be the number of a document.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>Whether it may.</returns>
    private static bool IsNumber(string value)
    {
        // An account may be parted by spaces: then only its beginning was taken.
        if (!value.Any(char.IsAsciiDigit) || IbanCode.IsValid(value.ToUpperInvariant()) || AccountStart().IsMatch(value))
        {
            return false;
        }

        if (!value.All(char.IsAsciiDigit))
        {
            return true;
        }

        var isTelephone = (value.Length == 10 && value[0] == '0') || (value.Length == 12 && value.StartsWith("380", StringComparison.Ordinal));
        return value.Length < AccountDigits && !isTelephone && !EdrpouCode.IsValid(value) && !TaxNumber.IsValid(value);
    }

    /// <summary>
    /// The name of a document with its number.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"^[^\p{L}\d]{0,3}(?:РАХУНОК|АКТ|ДОГОВІР|КОНТРАКТ|НАКАЗ|РОЗПОРЯДЖЕННЯ|ВИДАТКОВА НАКЛАДНА|НАКЛАДНА|ПРОТОКОЛ|ДОВІДКА|ДОДАТКОВА УГОДА|ЗВІТ|ЛИСТ)(?!\p{L})(?<gap>[^№]{0,60}?)(?:№|(?<![\p{L}\d])N[OО]?(?!\p{L}))[ .:]{0,4}(?<n>[\p{L}\d][\p{L}\d/.\-]{0,60})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Titled();

    /// <summary>
    /// The beginning of a Ukrainian account; its "A" may be Cyrillic.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"^[Uu][AaАа]\d{2}(?:\d{4}|$)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex AccountStart();

    /// <summary>
    /// The number beside the word for what was sent out.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})ВИХ(?:ІДНИЙ|ІД)?\.?(?: НОМЕР)? {0,3}(?:№|N)?[ .:]{0,3}(?<n>[\p{L}\d][\p{L}\d/.\-]{0,60})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Outgoing();

    /// <summary>
    /// A number without a name before it.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?:^|[ ,])(?:№|N) {0,3}(?<n>[\p{L}\d][\p{L}\d/.\-]{0,60})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Bare();

    /// <summary>
    /// The number and the day of the document a letter answers.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})НА {0,3}(?:ВАШ )?(?:№|N) {0,3}(?<n>[\p{L}\d][\p{L}\d/.\-]{0,60}) {1,3}ВІД(?!\p{L})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Answered();

    /// <summary>
    /// What says that the next number belongs to something else.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"ДОГОВОР|КОНТРАКТУ|НАКАЗУ|РАХУНКУ|РАХУНКА|ТЕЛ|ІПН|ПАСПОРТ|ЄДРПОУ|КОД|(?<!\p{L})НА {0,3}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Foreign();
}
