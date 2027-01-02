using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The text taken out of each type of file, and what becomes of a file that has none or cannot be read.
/// </summary>
public sealed class TextExtractionTests
{
    /// <summary>
    /// The page tree of a file with one page: the content is object 4, the font <c>F1</c> object 5.
    /// </summary>
    private static readonly (int Number, string Body)[] OnePage =
    [
        (1, "<< /Type /Catalog /Pages 2 0 R >>"),
        (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /Resources << /Font << /F1 5 0 R >> /XObject << /X1 8 0 R >> >> >>"),
        (3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"),
    ];

    [Fact]
    public async Task A_pdf_with_a_simple_font_is_read_with_its_words_apart()
    {
        // Two lines, a gap made by a number of TJ, and kerning that parts nothing.
        var pdf = Pdf(
            "BT /F1 12 Tf 72 700 Td (Hello) Tj 0 -14 Td [(wo) 20 (rld) -400 (again)] TJ T* (\\(end\\)) ' ET",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");

        Assert.Equal(new ExtractedText(DocumentTextState.Indexed, "Hello world again (end)") { IsSparse = true }, await ReadAsync("a.pdf", pdf));
    }

    [Fact]
    public async Task A_pdf_with_a_composite_font_is_read_by_its_map_to_unicode()
    {
        // 0001 "Н", 0002 "а", 0003-0005 "к", "л", "м" by a range, 0006 a ligature.
        const string map = "1 begincodespacerange <0000> <FFFF> endcodespacerange\n"
            + "2 beginbfchar <0001> <041D> <0002> <0430> endbfchar\n1 beginbfrange <0003> <0005> <043A> endbfrange\n1 beginbfchar <0006> <FB01> endbfchar";
        var pdf = Pdf(
            "BT /F1 10 Tf 1 0 0 1 72 700 Tm <00010002000300020004> Tj ET BT /F1 10 Tf 1 0 0 1 300 700 Tm <0006> Tj ET",
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts [6 0 R] /ToUnicode 7 0 R >>",
            (6, "<< /Type /Font /Subtype /CIDFontType2 /DW 600 /W [1 [700 500] 3 5 550] >>"),
            (7, PdfFixture.Stream("/Filter /FlateDecode", PdfFixture.Flate(Encoding.ASCII.GetBytes(map)))));

        Assert.Equal("Накал fi", (await ReadAsync("a.pdf", pdf)).Text);
    }

    [Fact]
    public async Task A_pdf_that_names_its_letters_is_read_by_the_names()
    {
        var pdf = Pdf(
            "BT /F1 10 Tf 72 700 Td (ABCDEF) Tj ET",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Test /Encoding << /Differences [65 /afii10017 /afii10104 /uni0491 /eacute /afii61352 /nothingknown] >> >>");

        Assert.Equal("Аїґé№", (await ReadAsync("a.pdf", pdf)).Text);
    }

    [Fact]
    public async Task The_text_of_a_form_is_read_and_a_form_that_draws_itself_ends()
    {
        var pdf = Pdf(
            "q 1 0 0 1 10 10 cm /X1 Do Q",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            (8, PdfFixture.Stream("/Type /XObject /Subtype /Form", Encoding.ASCII.GetBytes("BT /F1 12 Tf (form) Tj ET /X1 Do"))));

        Assert.StartsWith("form", (await ReadAsync("a.pdf", pdf)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_scan_has_no_text_and_an_image_in_the_content_is_passed_over()
    {
        var pdf = Pdf("q 100 0 0 100 0 0 cm BI /W 2 /H 1 /BPC 8 /CS /G ID (( EI Q", "<< /Type /Font /Subtype /Type1 >>");

        Assert.Equal(ExtractedText.NoText, await ReadAsync("scan.pdf", pdf));

        // Its words are to be recognized, like those of a picture; a page full of text is no scan.
        Assert.True(Scans.IsScan("scan.PDF", ExtractedText.NoText));
        Assert.True(Scans.IsScan("photo.JPG", ExtractedText.Unsupported));
        Assert.False(Scans.IsScan("old.doc", ExtractedText.Unsupported));
        Assert.False(Scans.IsScan("empty.txt", ExtractedText.NoText));
        Assert.False(Scans.IsScan("locked.pdf", ExtractedText.Failed(TextFailureCodes.Encrypted)));
        var full = await ReadAsync("full.pdf", Pdf($"BT /F1 12 Tf ({new string('a', TextExtraction.UsualLetters)}) Tj ET", "<< /Type /Font /Subtype /Type1 >>"));
        Assert.Equal((DocumentTextState.Indexed, false), (full.State, full.IsSparse));
    }

    [Fact]
    public async Task An_encrypted_and_a_damaged_pdf_fail_with_their_reasons()
    {
        var encrypted = PdfFixture.Write("/Root 1 0 R /Encrypt << /Filter /Standard >>", OnePage);

        Assert.Equal(ExtractedText.Failed(TextFailureCodes.Encrypted), await ReadAsync("a.pdf", Encoding.Latin1.GetBytes(encrypted)));
        Assert.Equal(ExtractedText.Failed(TextFailureCodes.Damaged), await ReadAsync("a.pdf", "%PDF-1.4 nothing"u8.ToArray()));
    }

    [Fact]
    public async Task A_pdf_beyond_the_limits_keeps_what_was_read_before_them()
    {
        var pages = Pdf("BT /F1 12 Tf (first) Tj ET " + string.Concat(Enumerable.Repeat("q Q ", 400_000)), "<< /Type /Font /Subtype /Type1 >>");
        using var extraction = new TextExtraction(PdfLimits.Default with { Deadline = TimeSpan.Zero }, 1000, NullLogger<TextExtraction>.Instance);

        // No time at all: whether a word was read before the clock was looked at decides which of the two answers it is.
        var text = await extraction.ExtractAsync("a.pdf", _ => Task.FromResult<Stream>(new MemoryStream(pages)), TestContext.Current.CancellationToken);
        Assert.True(text is { State: DocumentTextState.Indexed, IsTruncated: true } or { State: DocumentTextState.Failed, FailureCode: TextFailureCodes.TooComplex });
    }

    [Fact]
    public async Task A_word_document_is_read_with_its_notes_and_without_deleted_text()
    {
        const string body = """
            <w:document xmlns:w="urn:w"><w:body><w:p><w:r><w:t>Дого</w:t></w:r><w:r><w:t>вір</w:t></w:r></w:p>
            <w:p><w:r><w:t>оренди</w:t><w:tab/><w:t>№5</w:t><w:delText>видалене</w:delText></w:r></w:p></w:body></w:document>
            """;
        var docx = Zip(("word/document.xml", body), ("word/footer1.xml", """<w:ftr xmlns:w="urn:w"><w:p><w:t>Сторінка</w:t></w:p></w:ftr>"""), ("word/styles.xml", """<w:t xmlns:w="urn:w">стиль</w:t>"""));

        Assert.Equal("Договір оренди №5 Сторінка", (await ReadAsync("a.docx", docx)).Text);
    }

    [Fact]
    public async Task A_workbook_is_read_by_its_texts_and_one_of_numbers_has_none()
    {
        const string sheet = """<worksheet xmlns="urn:x"><row><c t="inlineStr"><is><t>Разом</t></is></c><c><v>125</v></c></row></worksheet>""";
        var workbook = Zip(("xl/sharedStrings.xml", """<sst xmlns="urn:x"><si><t>Назва</t></si><si><r><t>Кіль</t></r><r><t>кість</t></r></si></sst>"""), ("xl/worksheets/sheet1.xml", sheet));
        var numbers = Zip(("xl/worksheets/sheet1.xml", """<worksheet xmlns="urn:x"><row><c><v>125</v></c></row></worksheet>"""));

        Assert.Equal("Назва Кількість Разом", (await ReadAsync("a.xlsx", workbook)).Text);
        Assert.Equal(ExtractedText.NoText, await ReadAsync("b.xlsx", numbers));
    }

    [Fact]
    public async Task An_open_document_is_read_without_its_tracked_deletions()
    {
        const string content = """
            <office:document-content xmlns:office="urn:o" xmlns:text="urn:t"><office:meta>поза</office:meta><office:body>
            <text:tracked-changes><text:p>видалене</text:p></text:tracked-changes><text:p>Акт<text:s/>звірки</text:p><text:p>квартал</text:p></office:body></office:document-content>
            """;

        Assert.Equal("Акт звірки квартал", (await ReadAsync("a.odt", Zip(("content.xml", content)))).Text);
    }

    [Fact]
    public async Task An_office_file_that_is_no_package_or_brings_entities_is_refused()
    {
        var entities = Zip(("word/document.xml", """<!DOCTYPE a [<!ENTITY b "c">]><a><t>&b;</t></a>"""));

        Assert.Equal(ExtractedText.Failed(TextFailureCodes.Damaged), await ReadAsync("a.docx", "PK nothing"u8.ToArray()));
        Assert.Equal(ExtractedText.Failed(TextFailureCodes.Damaged), await ReadAsync("a.docx", entities));
        Assert.Equal(ExtractedText.Failed(TextFailureCodes.Damaged), await ReadAsync("a.docx", Zip(("other.xml", "<a/>"))));
    }

    [Fact]
    public async Task A_text_file_is_read_in_unicode_only()
    {
        Assert.Equal("Перший другий", (await ReadAsync("a.txt", Encoding.UTF8.GetBytes("Перший\r\n\tдругий\u200B\uE000"))).Text);
        Assert.Equal("Наказ", (await ReadAsync("a.txt", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Наказ")])).Text);
        Assert.Equal(ExtractedText.Failed(TextFailureCodes.Encoding), await ReadAsync("a.txt", [0xCD, 0xE0, 0xEA, 0xE0, 0xE7]));
        Assert.Equal(ExtractedText.NoText, await ReadAsync("a.txt", " \r\n"u8.ToArray()));
    }

    [Fact]
    public async Task The_lines_are_kept_only_for_whoever_asks_for_them()
    {
        const string body = """<w:document xmlns:w="urn:w"><w:body><w:p><w:t>Акт</w:t></w:p><w:p><w:t>№ 5</w:t></w:p></w:body></w:document>""";
        var docx = Zip(("word/document.xml", body));
        var pdf = Pdf("BT /F1 12 Tf 72 700 Td (Hello) Tj 0 -14 Td (world) Tj ET", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");

        Assert.Equal("Акт № 5", (await ReadAsync("a.docx", docx)).Text);
        Assert.Equal("Акт\n№ 5", (await ReadAsync("a.docx", docx, keepsLines: true)).Text);
        Assert.Equal("Hello\nworld", (await ReadAsync("a.pdf", pdf, keepsLines: true)).Text);
        Assert.Equal("Перший\nдругий", (await ReadAsync("a.txt", Encoding.UTF8.GetBytes("Перший\r\nдругий"), keepsLines: true)).Text);

        // An older encoding is guessed only where a person looks at what was read.
        Assert.Equal("Наказ", (await ReadAsync("a.txt", [0xCD, 0xE0, 0xEA, 0xE0, 0xE7], keepsLines: true)).Text);
    }

    [Fact]
    public async Task A_long_text_is_cut_and_marked()
    {
        var text = await ReadAsync("a.txt", Encoding.UTF8.GetBytes("слово інше"), maxTextBytes: 12);

        Assert.Equal((DocumentTextState.Indexed, "слово", true), (text.State, text.Text, text.IsTruncated));
    }

    [Fact]
    public async Task A_type_that_is_not_read_is_not_even_opened_and_a_storage_that_fails_is_a_reason()
    {
        using var extraction = new TextExtraction(PdfLimits.Default, 1000, NullLogger<TextExtraction>.Instance);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(ExtractedText.Unsupported, await extraction.ExtractAsync("photo.png", static _ => throw new InvalidOperationException("opened"), token));
        Assert.Equal(ExtractedText.Failed(TextFailureCodes.Storage), await extraction.ExtractAsync("a.txt", static _ => throw new FileNotFoundException(), token));
    }

    [Theory]
    [InlineData("Договір оренди", "договір:* & оренди:*")]
    [InlineData("d & !f | (g) <-> j:* '", "d:* & f:* & g:* & j:*")]
    [InlineData("комп'ютер КОМП", "комп:* & ютер:*")]
    [InlineData("01-02/2026", "01:* & 02:* & 2026:*")]
    [InlineData("1 2 3 4 5 6 7 8 9 d f g", "1:* & 2:* & 3:* & 4:* & 5:* & 6:* & 7:* & 8:* & 9:* & d:*")]

    // The letters a scan and a keyboard mix up count as one: «ґ» as «г», a Latin letter as the Cyrillic one its capital looks like.
    [InlineData("Ґудзь PHOKПП OPH", "гудзь:* & рнокпп:* & орн:*")]
    [InlineData("Contract bank", "соnтrаст:* & ваnк:*")]
    [InlineData("&|!:*()\\", null)]
    [InlineData(null, null)]
    public void The_words_of_a_search_hold_no_operators(string? search, string? query) => Assert.Equal(query, SearchTerms.Parse(search)?.Query);

    [Fact]
    public void A_snippet_marks_the_words_and_shows_another_piece_for_a_word_far_away()
    {
        var filler = string.Join(' ', Enumerable.Repeat("текст", 100));
        var snippet = SnippetText.Cut($"{filler} Договору {filler} орендар {filler}", SearchTerms.Parse("договор оренд")!)!;

        Assert.Contains("\uE000Договору\uE001", snippet, StringComparison.Ordinal);
        Assert.Contains("\uE000орендар\uE001", snippet, StringComparison.Ordinal);
        Assert.StartsWith("…текст", snippet, StringComparison.Ordinal);
        Assert.EndsWith("текст…", snippet, StringComparison.Ordinal);
        Assert.InRange(snippet.Length, 100, 400);
        Assert.Equal("\uE000Оренда\uE001 землі", SnippetText.Cut("Оренда землі", SearchTerms.Parse("оренд")!));
        Assert.Null(SnippetText.Cut(filler, SearchTerms.Parse("немає")!));

        // The words are marked as the index finds them: by the letters that count as one.
        Assert.Equal("\uE000Гудзь\uE001 та \uE000OPH\uE001", SnippetText.Cut("Гудзь та OPH", SearchTerms.Parse("ґудзь орн")!));
    }

    [Theory]
    [InlineData("Наказ Ne 90/1 від 09.06", "Наказ № 90/1 від 09.06")]
    [InlineData("лист Мо 12, (Хо15) та No7, N°3", "лист № 12, (№ 15) та № 7, № 3")]
    [InlineData("PHOKПП 1234567890, ТOB «Уkраїна»", "РНОКПП 1234567890, ТОВ «Україна»")]

    // A Latin word, a word with a Latin letter that looks like no Cyrillic one, and a word before no number stay.
    [InlineData("OPH IBAN UA12 Nemo 5 Номер 5 Мова Wордs", "OPH IBAN UA12 Nemo 5 Номер 5 Мова Wордs")]
    public void The_known_misreadings_of_a_scan_are_mended(string recognized, string mended) => Assert.Equal(mended, RecognizedWords.Mend(recognized));

    /// <summary>
    /// Reads the text of a file.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="content">Its content.</param>
    /// <param name="maxTextBytes">The most bytes of text.</param>
    /// <param name="keepsLines">Whether the lines are kept.</param>
    /// <returns>The answer.</returns>
    private static async Task<ExtractedText> ReadAsync(string name, byte[] content, int maxTextBytes = 100_000, bool keepsLines = false)
    {
        using var extraction = new TextExtraction(PdfLimits.Default, maxTextBytes, NullLogger<TextExtraction>.Instance, keepsLines);
        return await extraction.ExtractAsync(name, _ => Task.FromResult<Stream>(new MemoryStream(content)), TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Builds a PDF of one page.
    /// </summary>
    /// <param name="content">The operators of the page.</param>
    /// <param name="font">The font <c>F1</c>.</param>
    /// <param name="others">Other objects, from number 6 on.</param>
    /// <returns>The file.</returns>
    private static byte[] Pdf(string content, string font, params (int Number, string Body)[] others)
        => Encoding.Latin1.GetBytes(PdfFixture.Write("/Root 1 0 R", [.. OnePage, (4, PdfFixture.Stream(string.Empty, Encoding.Latin1.GetBytes(content))), (5, font), .. others]));

    /// <summary>
    /// Builds a ZIP package.
    /// </summary>
    /// <param name="parts">Its parts.</param>
    /// <returns>The package.</returns>
    private static byte[] Zip(params (string Name, string Text)[] parts)
    {
        using var buffer = new MemoryStream();
        using (var package = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in parts)
            {
                using var part = package.CreateEntry(name).Open();
                part.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return buffer.ToArray();
    }
}
