using System.Text.RegularExpressions;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Hides the taxpayer numbers of a line from whoever is not shown them. Whatever has ten digits is taken for one: a mistyped
/// or misread number is personal data as well.
/// </summary>
internal static partial class PersonalCodes
{
    /// <summary>
    /// How many digits stay.
    /// </summary>
    private const int ShownDigits = 4;

    /// <summary>
    /// Hides them, at the same length.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The line to show.</returns>
    public static string Hide(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Ten().Replace(line, static match => match.Value.Count(char.IsAsciiDigit) > match.Length / 2
            ? string.Concat(new string('*', match.Length - ShownDigits), match.ValueSpan[^ShownDigits..])
            : match.Value);
    }

    /// <summary>
    /// Ten digits, or letters a recognition takes them for.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<![\p{L}\d])[\dОOоoЗзІIlіВB]{10}(?![\p{L}\d])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Ten();
}
