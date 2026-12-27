using System.Text.RegularExpressions;
using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Finds the bank accounts of a text. They are only shown: whose they are the cabinet does not know.
/// </summary>
internal static partial class IbanFinder
{
    /// <summary>
    /// Finds them.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The accounts whose check digits are right.</returns>
    public static IEnumerable<Finding> Find(CaptureText text)
    {
        foreach (var line in text.Lines)
        {
            foreach (Match match in Account().Matches(line.Match))
            {
                var code = $"UA{string.Concat(match.Value.Where(char.IsAsciiDigit))}";
                if (IbanCode.IsValid(code))
                {
                    var isNamed = Label().IsMatch(line.Match[..match.Index]);
                    yield return new Finding(
                        CapturedField.Iban,
                        code,
                        isNamed ? CaptureLevel.Reliable : CaptureLevel.Check,
                        0,
                        isNamed ? [CaptureReason.CheckDigit, CaptureReason.NextToLabel] : [CaptureReason.CheckDigit],
                        line,
                        match.Index,
                        match.Length);
                }
            }
        }
    }

    /// <summary>
    /// A Ukrainian account, in groups or in one piece; its "A" may be Cyrillic.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<![\p{L}\d])U[AА](?: ?\d){27}(?!\d)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Account();

    /// <summary>
    /// The words an account is named by.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"IBAN|РАХУН|Р/Р|П/Р", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Label();
}
