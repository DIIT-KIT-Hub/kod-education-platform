using System.Globalization;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Finds the whole amount of a document beside the word for it, and its currency where the text names one. An amount without
/// the tax, an advance or a fine is not the whole one. Where the digits and the words differ both are proposed: the
/// cabinet does not know which of them is right.
/// </summary>
internal static partial class AmountFinder
{
    /// <summary>
    /// How far the amount without the tax and the tax may be from the whole, by rounding.
    /// </summary>
    private const decimal Rounding = 0.02m;

    /// <summary>
    /// The most sums without a tax, and the most taxes, compared with an amount.
    /// </summary>
    private const int MaxParts = 50;

    /// <summary>
    /// Finds the amounts and the currency.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The values.</returns>
    public static IEnumerable<Finding> Find(CaptureText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = AmountInWords.Find(text);
        var totals = Findings.Settle(Confirm(FindTotals(text), words, FindSums(text)));
        return totals.Concat(FindCurrency(text, totals, words));
    }

    /// <summary>
    /// The amounts beside the words for the whole, the strongest words first.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The amounts.</returns>
    private static List<Finding> FindTotals(CaptureText text)
    {
        var found = new List<Finding>();
        for (var i = 0; i < text.Lines.Count; i++)
        {
            var line = text.Lines[i];
            var anchor = Total().Match(line.Match);
            if (!anchor.Success || NotWhole().IsMatch(line.Match.AsSpan(0, anchor.Index)))
            {
                continue;
            }

            var start = anchor.Index + anchor.Length;
            var including = Including().Match(line.Match, start);
            var end = including.Success ? including.Index : line.Match.Length;
            if (NotWhole().IsMatch(line.Match.AsSpan(start, end - start)))
            {
                continue;
            }

            var amount = AmountsOn(line, start, end).LastOrDefault();
            if (amount is null && i + 1 < text.Lines.Count && Leading().IsMatch(text.Lines[i + 1].Match))
            {
                amount = AmountsOn(text.Lines[i + 1], 0, text.Lines[i + 1].Match.Length).FirstOrDefault();
            }

            if (amount is not null)
            {
                found.Add(amount with { Rank = RankOf(anchor) });
            }
        }

        return found;
    }

    /// <summary>
    /// Compares the amounts with the sums and with the words.
    /// </summary>
    /// <param name="totals">The amounts.</param>
    /// <param name="words">The amounts in words.</param>
    /// <param name="sums">What the parts of the text make up.</param>
    /// <returns>The amounts with what confirms them.</returns>
    private static IEnumerable<Finding> Confirm(List<Finding> totals, IReadOnlyList<(decimal Amount, CaptureLine Line)> words, List<decimal> sums)
    {
        var isSaid = totals.Exists(t => words.Any(w => w.Amount == Read(t.Value)));
        foreach (var total in totals)
        {
            var amount = Read(total.Value);
            var confirmed = sums.Any(s => Math.Abs(s - amount) <= Rounding) ? total with { Rank = 0, Reasons = [.. total.Reasons, CaptureReason.SumsUp] } : total;
            if (words.Any(w => w.Amount == amount))
            {
                confirmed = confirmed with { Level = CaptureLevel.Reliable, Reasons = [.. confirmed.Reasons, CaptureReason.MatchesWords] };
            }
            else if (words.Count > 0 && !isSaid)
            {
                confirmed = confirmed with { Level = CaptureLevel.Possible, Reasons = [.. confirmed.Reasons, CaptureReason.DiffersFromWords] };
            }

            yield return confirmed;
        }

        if (totals.Count > 0 && !isSaid)
        {
            foreach (var (amount, line) in words)
            {
                yield return new Finding(CapturedField.Amount, Write(amount), CaptureLevel.Possible, 0, [CaptureReason.DiffersFromWords], line, 0, 0);
            }
        }
    }

    /// <summary>
    /// What the amounts without the tax make up with the tax.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The sums.</returns>
    private static List<decimal> FindSums(CaptureText text)
    {
        var without = new List<decimal>();
        var taxes = new List<decimal>();
        foreach (var line in text.Lines)
        {
            var isWithout = WithoutTax().IsMatch(line.Match);
            var tax = isWithout ? Match.Empty : Tax().Match(line.Match);
            if ((!isWithout && !tax.Success) || AmountsOn(line, tax.Index, line.Match.Length).LastOrDefault() is not { } amount)
            {
                continue;
            }

            var part = isWithout ? without : taxes;
            if (part.Count < MaxParts)
            {
                part.Add(Read(amount.Value));
            }
        }

        return [.. without.SelectMany(w => taxes.Select(t => w + t))];
    }

    /// <summary>
    /// The currency where the text names it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="totals">The amounts found.</param>
    /// <param name="words">The amounts in words, which are of hryvnias.</param>
    /// <returns>The currencies.</returns>
    private static IReadOnlyList<Finding> FindCurrency(CaptureText text, IReadOnlyList<Finding> totals, IReadOnlyList<(decimal Amount, CaptureLine Line)> words)
    {
        var lines = totals.Take(1).Select(static t => t.Line).Concat(text.Lines.Where(static l => CurrencyLabel().IsMatch(l.Match)));
        var found = lines
            .SelectMany(static l => Money().Matches(l.Match).Select(m => new Finding(CapturedField.Currency, CodeOf(m), CaptureLevel.Check, 0, [CurrencyLabel().IsMatch(l.Match) ? CaptureReason.NextToLabel : CaptureReason.NextToTotal], l, m.Index, m.Length)))
            .ToList();
        if (found.Count == 0 && totals.Count > 0 && words.Count > 0)
        {
            found.Add(new Finding(CapturedField.Currency, "UAH", CaptureLevel.Check, 0, [CaptureReason.MatchesWords], words[0].Line, 0, 0));
        }

        return Findings.Settle(found);
    }

    /// <summary>
    /// The amounts written between two places of a line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="start">The first place.</param>
    /// <param name="end">The place after the last one.</param>
    /// <returns>The amounts in their order; those with one or three decimals are only possible.</returns>
    private static IEnumerable<Finding> AmountsOn(CaptureLine line, int start, int end)
    {
        foreach (Match match in Amount().Matches(line.Match))
        {
            if (match.Index < start || match.Index >= end)
            {
                continue;
            }

            var whole = string.Concat(match.Groups["i"].Value.Where(char.IsAsciiDigit));
            var decimals = match.Groups["k"].Success ? match.Groups["k"].Value : match.Groups["f"].Value;
            var amount = decimal.Parse($"{whole}.{decimals}0", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            if (amount is > 0 and <= ContractTerms.MaxAmount)
            {
                var level = decimals.Length is 0 or 2 ? CaptureLevel.Check : CaptureLevel.Possible;
                yield return new Finding(CapturedField.Amount, Write(amount), level, 0, [CaptureReason.NextToTotal], line, match.Index, match.Length);
            }
        }
    }

    /// <summary>
    /// How strong the words for the whole are.
    /// </summary>
    /// <param name="anchor">The words.</param>
    /// <returns>The rank, one for the strongest.</returns>
    private static int RankOf(Match anchor)
    {
        if (anchor.Groups["pay"].Success)
        {
            return 1;
        }

        if (anchor.Groups["tax"].Success)
        {
            return 2;
        }

        return anchor.Groups["price"].Success ? 3 : 4;
    }

    /// <summary>
    /// The code of a currency.
    /// </summary>
    /// <param name="match">What the text calls it.</param>
    /// <returns>The code.</returns>
    private static string CodeOf(Match match)
    {
        if (match.Groups["uah"].Success)
        {
            return "UAH";
        }

        return match.Groups["usd"].Success ? "USD" : "EUR";
    }

    /// <summary>
    /// Writes an amount in its one form.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <returns>The amount with a point and two decimals.</returns>
    private static string Write(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads an amount in that form.
    /// </summary>
    /// <param name="value">The written amount.</param>
    /// <returns>The amount.</returns>
    private static decimal Read(string value) => decimal.Parse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    /// <summary>
    /// The words for the whole amount.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:(?<pay>(?:(?:ВСЬОГО|УСЬОГО|РАЗОМ|СУМА) )?ДО СПЛАТИ)|(?<tax>(?:ВСЬОГО|УСЬОГО|РАЗОМ|СУМА) (?:З|ІЗ) ПДВ)|(?<price>ЗАГАЛЬНА (?:ВАРТІСТЬ|СУМА)|(?:ЦІНА|СУМА|ВАРТІСТЬ) (?:ЦЬОГО )?ДОГОВОРУ)|ВСЬОГО|УСЬОГО|РАЗОМ)(?!\p{L})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Total();

    /// <summary>
    /// What says that an amount is not the whole one.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"БЕЗ ПДВ|АВАНС|ПЕРЕДОПЛАТ|(?<!\p{L})ПЕН[ЯІЮ]|ШТРАФ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex NotWhole();

    /// <summary>
    /// Where the tax inside the amount begins.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})(?:[УВ] ?Т\. ?Ч|[УВ] ТОМУ ЧИСЛІ|КРІМ ТОГО)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Including();

    /// <summary>
    /// An amount without the tax.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"БЕЗ ПДВ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex WithoutTax();

    /// <summary>
    /// The tax itself.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!(?:^|[^\p{L}])(?:З|ІЗ|БЕЗ) )(?<!\p{L})ПДВ(?!\p{L})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Tax();

    /// <summary>
    /// A line that begins with a number.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"^[^\d\p{L}]{0,5}\d", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Leading();

    /// <summary>
    /// The word for the currency.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\p{L})ВАЛЮТА(?!\p{L})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex CurrencyLabel();

    /// <summary>
    /// A currency.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<uah>(?<!\p{L})(?:ГРН|ГРИВ\p{L}{1,4}|UAH)(?!\p{L})|₴)|(?<usd>(?<!\p{L})(?:USD|ДОЛАР\p{L}{0,3})(?!\p{L})|\$)|(?<eur>(?<!\p{L})(?:EUR|ЄВРО)(?!\p{L})|€)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Money();

    /// <summary>
    /// An amount: groups of three digits after one space or an apostrophe, decimals after a comma or a point, or kopecks apart; no percentage and no part of another number.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<![\d.,/№-])(?<i>\d{1,3}(?:[ ']\d{3}){1,4}(?!\d)|\d{1,13})(?:[.,](?<f>\d{1,3})| ?(?:ГРН|ГРИВ\p{L}{1,4})\.?,? {0,2}(?<k>\d{2}) ?КОП)?(?!\d|[.,/]\d| ?%| ?КОП)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Amount();
}
