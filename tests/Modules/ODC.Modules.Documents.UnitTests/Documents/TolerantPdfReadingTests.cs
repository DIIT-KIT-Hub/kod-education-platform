using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The text of files whose writers broke a rule, as scanners and protected official documents do: the search reads them as
/// viewers do, while the check of a signature still refuses them. Found on a corpus of eleven thousand real documents
/// (<c>docs/reviews/2027-01-02-text-corpus.md</c>).
/// </summary>
public sealed class TolerantPdfReadingTests
{
    /// <summary>
    /// The font of the page.
    /// </summary>
    private const string Font = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>";

    /// <summary>
    /// A file of one page whose content is object 4 and whose font is object 5.
    /// </summary>
    private static readonly (int Number, string Body)[] OnePage =
    [
        (1, "<< /Type /Catalog /Pages 2 0 R >>"),
        (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /Resources << /Font << /F1 5 0 R >> /XObject << /X1 6 0 R >> >> >>"),
        (3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"),
    ];

    [Fact]
    public async Task A_table_that_begins_at_1_with_the_free_row_is_counted_from_0()
    {
        // What many scanners write: "xref 1 6", then the free row of object 0 and the rows of objects 1 to 5.
        var pdf = Pdf("BT /F1 12 Tf (Order of the day) Tj ET");
        var at = pdf.IndexOf("xref\n", StringComparison.Ordinal);
        var table = new StringBuilder("xref\n1 6\n0000000000 65535 f \n");
        for (var number = 1; number <= 5; number++)
        {
            table.Append(CultureInfo.InvariantCulture, $"{PdfFixture.OffsetOf(pdf, number):D10} 00000 n \n");
        }

        var shifted = string.Concat(pdf.AsSpan(0, at), table.ToString(), pdf.AsSpan(pdf.IndexOf("trailer", StringComparison.Ordinal)));

        Assert.Equal("Order of the day", (await ReadAsync(shifted)).Text);
        Assert.Throws<PdfStructureException>(() => Strict(shifted));
    }

    [Fact]
    public async Task A_key_written_twice_takes_its_last_value()
    {
        // The trailer of a well-known scanner's program names its information four times.
        var pdf = PdfFixture.Write("/Root 1 0 R /Info 7 0 R /Info 8 0 R", [.. OnePage, Content("BT /F1 12 Tf (Twice named) Tj ET"), (5, Font)]);

        Assert.Equal("Twice named", (await ReadAsync(pdf)).Text);
        Assert.Throws<PdfStructureException>(() => Strict(pdf));
    }

    [Fact]
    public async Task A_stream_with_a_wrong_length_ends_at_its_keyword()
    {
        // Too short and too long: the data goes to the next endstream either way, also that of an image the page draws.
        const string Content = "BT /F1 12 Tf (Length is wrong) Tj ET /X1 Do";
        foreach (var length in new[] { 3, 4000 })
        {
            var pdf = PdfFixture.Write(
                "/Root 1 0 R",
                [
                    .. OnePage,
                    (4, string.Create(CultureInfo.InvariantCulture, $"<< /Length {length} >> stream\n{Content}\nendstream")),
                    (5, Font),
                    (6, "<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /Length 9000 >> stream\nxx\nendstream"),
                ]);

            Assert.Equal("Length is wrong", (await ReadAsync(pdf)).Text);
            Assert.Throws<PdfStructureException>(() => Strict(pdf).Get(4));
        }
    }

    [Fact]
    public async Task A_file_protected_only_from_copying_is_read_and_one_that_asks_a_password_is_not()
    {
        // Written by LibreOffice: the first with a password of permissions alone (RC4, 128 bits), which every viewer opens
        // without asking; the second with a password to open it. Files of AES-128 and AES-256 were read in the corpus.
        var restricted = await ReadAsync(Fixture("restricted-rc4.pdf"));
        var closed = await ReadAsync(Fixture("closed.pdf"));

        Assert.Equal((DocumentTextState.Indexed, "Protected words of the cabinet"), (restricted.State, restricted.Text));
        Assert.Equal(ExtractedText.Failed(TextFailureCodes.Encrypted), closed);

        // The check of a signature opens neither.
        Assert.False(Strict(Encoding.Latin1.GetString(Fixture("restricted-rc4.pdf"))).Unlock());
    }

    [Fact]
    public void A_damaged_pdf_is_shown_to_the_recognizer_and_one_that_needs_a_password_is_not()
    {
        Assert.True(Scans.IsScan("torn.pdf", ExtractedText.Failed(TextFailureCodes.Damaged)));
        Assert.False(Scans.IsScan("locked.pdf", ExtractedText.Failed(TextFailureCodes.Encrypted)));
        Assert.False(Scans.IsScan("huge.pdf", ExtractedText.Failed(TextFailureCodes.TooComplex)));
        Assert.False(Scans.IsScan("torn.docx", ExtractedText.Failed(TextFailureCodes.Damaged)));
    }

    /// <summary>
    /// Reads a file as the check of a signature does.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The file read.</returns>
    private static PdfFile Strict(string pdf)
    {
        var bytes = Encoding.Latin1.GetBytes(pdf);
        return PdfFile.Read(bytes, bytes.Length, new PdfBudget(PdfLimits.Default));
    }

    /// <summary>
    /// Builds a file of one page.
    /// </summary>
    /// <param name="content">The operators of the page.</param>
    /// <returns>The file.</returns>
    private static string Pdf(string content) => PdfFixture.Write("/Root 1 0 R", [.. OnePage, Content(content), (5, Font)]);

    /// <summary>
    /// The content of the page, object 4.
    /// </summary>
    /// <param name="content">The operators.</param>
    /// <returns>The object.</returns>
    private static (int Number, string Body) Content(string content) => (4, PdfFixture.Stream(string.Empty, Encoding.Latin1.GetBytes(content)));

    /// <summary>
    /// Reads a file written by another program.
    /// </summary>
    /// <param name="name">Its name among the fixtures.</param>
    /// <returns>Its bytes.</returns>
    private static byte[] Fixture(string name)
        => File.ReadAllBytes(Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "Modules", "ODC.Modules.Documents.UnitTests", "Fixtures", "encrypted", name));

    /// <summary>
    /// Reads the text of a file as the search does.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>What was read.</returns>
    private static Task<ExtractedText> ReadAsync(string pdf) => ReadAsync(Encoding.Latin1.GetBytes(pdf));

    /// <summary>
    /// Reads the text of a file as the search does.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>What was read.</returns>
    private static async Task<ExtractedText> ReadAsync(byte[] pdf)
    {
        using var extraction = new TextExtraction(PdfLimits.Default, 100_000, NullLogger<TextExtraction>.Instance, keepsLines: false);
        return await extraction.ExtractAsync("a.pdf", _ => Task.FromResult<Stream>(new MemoryStream(pdf)), TestContext.Current.CancellationToken);
    }
}
