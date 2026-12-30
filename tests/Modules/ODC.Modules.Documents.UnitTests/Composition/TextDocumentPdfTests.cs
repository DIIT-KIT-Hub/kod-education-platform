using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Pdf;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Composition;

/// <summary>
/// The PDF of a text written in the cabinet: the strict reader of the server reads every sample, its text can be copied,
/// and the same text gives the same file.
/// </summary>
public sealed partial class TextDocumentPdfTests
{
    /// <summary>
    /// The sample with everything a text may hold; also the fixture the client's strict reader reads.
    /// </summary>
    private const string Everything = """
        <h1>Розділ</h1><p style="text-align: justify">Їжак, ґанок, єдність, п'ять і пʼять: №&nbsp;1 — «лапки», 100&nbsp;%.</p>
        <h2>Підрозділ</h2><p style="text-align: center"><strong>жирний</strong> <em>похилий</em> <u>підкреслений</u> <strong><em><u>усе</u></em></strong></p>
        <h3>Пункт</h3><p style="text-align: right">праворуч<br>другий рядок</p>
        <ul><li><p>перший</p><ul><li><p>вкладений</p></li></ul></li><li><p>другий</p></li></ul>
        <ol start="3"><li><p>третій</p></li><li><p>четвертий</p></li></ol>
        <table><tbody><tr><th><p>Назва</p></th><th><p>Сума</p></th></tr><tr><td colspan="2"><p>Разом</p></td></tr><tr><td><p>А</p></td><td><p>1</p></td></tr></tbody></table><p></p>
        """;

    /// <summary>
    /// Gets the bodies every one of which the strict reader must read.
    /// </summary>
    public static TheoryData<string> Bodies =>
    [
        "<p>Текст</p>",
        string.Empty,
        "<p></p>",
        Everything,
        $"<p>{new string('щ', 5000)}</p>",
        string.Concat(Enumerable.Repeat("<p>Рядок довгого документа, якого вистачить на кілька сторінок.</p>", 300)),
        $"<table><tbody>{string.Concat(Enumerable.Repeat("<tr><td><p>Ліворуч</p></td><td><p>Праворуч</p></td></tr>", 200))}</tbody></table>",
        $"<table><tbody><tr>{string.Concat(Enumerable.Repeat("<td><p>довгеслово</p></td>", TextDocumentReader.MaxColumns))}</tr></tbody></table>",
        "<p>(дужки) \\ зворотна &lt;&lt; /Type /Catalog &gt;&gt; endobj</p>",
    ];

    [Theory]
    [MemberData(nameof(Bodies))]
    public void The_strict_reader_reads_every_sample(string html)
    {
        var pdf = Write(html);

        PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default)).CheckObjects();
    }

    [Fact]
    public void The_same_text_gives_the_same_bytes()
    {
        Assert.Equal(Write(Everything), Write(Everything));
        Assert.NotEqual(Sample("<p>а</p>").Digest(), Sample("<p>б</p>").Digest());
    }

    [Fact]
    public void A_long_text_goes_on_over_pages()
    {
        Assert.Equal(1, PagesOf(Write("<p>Текст</p>")));
        Assert.True(PagesOf(Write(string.Concat(Enumerable.Repeat("<p>Рядок</p>", 300)))) > 3);
    }

    [Fact]
    public void A_word_longer_than_a_line_is_broken_instead_of_lost()
    {
        Assert.True(PagesOf(Write($"<p>{new string('щ', 20000)}</p>")) > 2);
    }

    [Fact]
    public void The_text_can_be_copied_as_it_was_written()
    {
        var unicode = UnicodeOf(Write("<p>Їґєʼ</p>"));

        foreach (var character in "Їґєʼ")
        {
            Assert.Contains($"<{(int)character:X4}>", unicode, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_character_that_cannot_be_normalized_does_not_stop_the_file()
    {
        // Review R10-E08.
        var pdf = Write("<p>а\uFFFEб</p>");

        PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default)).CheckObjects();
    }

    [Fact]
    public void Half_a_character_is_named_like_any_the_font_does_not_have()
        => Assert.Contains("\uFFFD", Assert.Throws<DomainException>(() => Write($"<p>а{'\uD83D'}б</p>")).Message, StringComparison.Ordinal);

    [Fact]
    public void A_character_the_font_does_not_have_is_named()
        => Assert.Contains("漢", Assert.Throws<DomainException>(() => Write("<p>漢字</p>")).Message, StringComparison.Ordinal);

    [Fact]
    public void A_text_beyond_the_limits_is_refused()
    {
        var wide = $"<table><tbody><tr>{string.Concat(Enumerable.Repeat("<td>а</td>", TextDocumentReader.MaxColumns + 1))}</tr></tbody></table>";
        var deep = string.Concat(Enumerable.Repeat("<ul><li>", TextDocumentReader.MaxDepth)) + "а";

        Assert.Throws<DomainException>(() => Write(wide));
        Assert.Throws<DomainException>(() => Write(deep));
        Assert.Throws<DomainException>(() => Write(string.Concat(Enumerable.Repeat("<p>а</p>", 60_000))));
    }

    [Fact]
    public void The_reader_keeps_the_structure_of_the_text()
    {
        var blocks = TextDocumentReader.Read(Everything);

        var paragraphs = blocks.OfType<TextParagraph>().ToList();
        Assert.Equal([1, 2, 3], paragraphs.Where(static p => p.Heading > 0).Select(static p => p.Heading));
        Assert.Equal(["•", "–", "•", "3.", "4."], paragraphs.Where(static p => p.Marker is not null).Select(static p => p.Marker));
        Assert.Contains(paragraphs, static p => p.Alignment == TextAlignment.Justify);
        Assert.Contains(paragraphs.SelectMany(static p => p.Spans), static s => s.Style == (TextStyle.Bold | TextStyle.Italic | TextStyle.Underline) && s.Text.Contains("усе", StringComparison.Ordinal));
        var table = Assert.Single(blocks.OfType<TextTable>());
        Assert.Equal((2, 3, 2), (table.Columns, table.Rows.Count, table.Rows[1][0].Columns));
    }

    /// <summary>
    /// Writes the fixture of the client's test (<c>textDocumentPdf.test.ts</c>) when asked with
    /// <c>ODC_UPDATE_TEXT_PDF=1</c>; its bytes are not compared, since the compression differs between machines.
    /// </summary>
    [Fact]
    public void The_fixture_of_the_client_is_a_file_of_this_writer()
    {
        var path = Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "fixtures", "text-document", "everything.pdf");
        if (Environment.GetEnvironmentVariable("ODC_UPDATE_TEXT_PDF") == "1")
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Write(Everything));
        }

        Assert.SkipUnless(File.Exists(path), "Write it with ODC_UPDATE_TEXT_PDF=1.");
        var pdf = File.ReadAllBytes(path);
        PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default)).CheckObjects();
    }

    /// <summary>
    /// The document with a body.
    /// </summary>
    /// <param name="html">The body.</param>
    /// <returns>The document.</returns>
    private static TextDocument Sample(string html) => new("Наказ про відпустки", "2026/000001", new DateOnly(2026, 12, 25), "Організація", html);

    /// <summary>
    /// Writes a document with a body.
    /// </summary>
    /// <param name="html">The body.</param>
    /// <returns>The PDF.</returns>
    private static byte[] Write(string html) => TextDocumentPdf.Write(Sample(html), PdfFonts.Embedded);

    /// <summary>
    /// Counts the pages of a file.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The number.</returns>
    private static int PagesOf(byte[] pdf) => PagePattern().Count(Encoding.Latin1.GetString(pdf));

    /// <summary>
    /// Reads the maps of the fonts to Unicode.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The maps.</returns>
    private static string UnicodeOf(byte[] pdf)
    {
        var file = PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default));
        return string.Concat(UnicodePattern().Matches(Encoding.Latin1.GetString(pdf))
            .Select(match => Encoding.ASCII.GetString(file.Decode(file.Get(int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture))!))));
    }

    /// <summary>
    /// A page of the file.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("/Type /Page /Parent", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
    private static partial Regex PagePattern();

    /// <summary>
    /// The reference of a font to its map to Unicode.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("/ToUnicode (?<number>[0-9]+) 0 R", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex UnicodePattern();
}
