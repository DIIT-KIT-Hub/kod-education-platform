using System.Diagnostics;
using System.Text.RegularExpressions;
using ODC.Platform.Infrastructure.Spreadsheets;

namespace ODC.Platform.UnitTests.Infrastructure.Spreadsheets;

/// <summary>
/// The text of an exported cell: never a formula, whatever the value holds, and in one pass over it.
/// </summary>
public sealed partial class SpreadsheetTextTests
{
    [Theory]
    [InlineData("Наказ", "Наказ")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("  @cmd", "  '@cmd")]
    [InlineData("\"=1\"", "\"'=1\"")]
    [InlineData("Іваненко; -2", "Іваненко; '-2")]
    [InlineData("Іван,=1+1", "Іван,'=1+1")]
    [InlineData("а|+1", "а|'+1")]
    [InlineData("\uFF1D1", "'\uFF1D1")]
    [InlineData("1-2=3", "1-2=3")]
    [InlineData("a =1", "a =1")]
    [InlineData("==", "'==")]
    [InlineData("=,=", "'=,'=")]
    [InlineData("\t=1", "'\t'=1")]
    [InlineData("\r\nтекст", "'\r\nтекст")]
    [InlineData("а\n \"-1", "а\n \"'-1")]
    public void A_sign_that_would_begin_a_formula_gets_an_apostrophe(string value, string expected)
        => Assert.Equal(expected, SpreadsheetText.Neutralize(value));

    [Fact]
    public void It_writes_what_the_former_pattern_wrote()
    {
        // Every text of six characters over the alphabet that matters: the pass decides as the regular expression did.
        char[] alphabet = ['=', '-', ',', '\t', ' ', '"', 'a', '\n'];
        var value = new char[6];
        for (var number = 0; number < 1 << 18; number++)
        {
            var rest = number;
            for (var i = 0; i < value.Length; i++)
            {
                value[i] = alphabet[rest & 7];
                rest >>= 3;
            }

            var text = new string(value);
            var former = FormerPattern().Replace(text, "$0'");
            former = former[0] is '\t' or '\r' or '\n' ? "'" + former : former;
            Assert.Equal(former, SpreadsheetText.Neutralize(text));
        }
    }

    [Fact]
    public void A_long_run_of_separators_costs_no_more_than_its_length()
    {
        // The former pattern looked from every separator of the run to its end (security test of 2026-12-28, S3-02): a
        // value of this length took it longer than its own time limit.
        var value = new string('\t', 2_000_000) + "x";
        var watch = Stopwatch.StartNew();

        var safe = SpreadsheetText.Neutralize(value);

        Assert.Equal(value.Length + 1, safe.Length);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Took {watch.Elapsed}.");
    }

    /// <summary>
    /// The pattern both exports used before: the place right before a formula sign at the start of a value or after a
    /// separator, white space and quotes in between.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("(^|[,;|\\t\\r\\n])[\\s\"]*(?=[=+\\-@\\uFF1D\\uFF0B\\uFF0D\\uFF20])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FormerPattern();
}
