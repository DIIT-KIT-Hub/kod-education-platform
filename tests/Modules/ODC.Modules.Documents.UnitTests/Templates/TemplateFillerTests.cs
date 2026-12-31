using System.IO.Compression;
using System.Text;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Services;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Templates;

/// <summary>
/// The placeholders of a Word template: how they are found and filled in, and which files are refused.
/// </summary>
public sealed class TemplateFillerTests
{
    /// <summary>
    /// The values of the tests.
    /// </summary>
    private static readonly Dictionary<string, string> Values = new(StringComparer.Ordinal) { ["title"] = "Наказ", ["partner"] = "ТОВ «Ромашка»" };

    [Fact]
    public void A_placeholder_split_between_runs_is_filled_in_where_it_begins()
    {
        var filled = Fill(DocxFixture.Build(DocxFixture.Paragraph("Назва: {", "{ti", "tle}", "} — кінець")));

        Assert.Equal("Назва: Наказ — кінець", DocxFixture.TextOf(filled));
    }

    [Fact]
    public void Tables_headers_and_footers_are_filled_in_too()
    {
        var table = $"<w:tbl><w:tr><w:tc>{DocxFixture.Paragraph("{{partner}}")}</w:tc></w:tr></w:tbl>";
        var filled = Fill(DocxFixture.Build(table, DocxFixture.Paragraph("{{ Title }}"), DocxFixture.Paragraph("{{title}}, {{title}}")));

        Assert.Equal("ТОВ «Ромашка»", DocxFixture.TextOf(filled));
        Assert.Equal("Наказ", DocxFixture.TextOf(filled, "word/header1.xml"));
        Assert.Equal("Наказ, Наказ", DocxFixture.TextOf(filled, "word/footer1.xml"));
    }

    [Fact]
    public void A_value_is_text_whatever_it_holds()
    {
        const string Hostile = "</w:t><w:p> & {{partner}} \u0001{{title}}";
        var filled = Fill(DocxFixture.Build(DocxFixture.Paragraph("{{title}}")), new Dictionary<string, string> { ["title"] = Hostile });

        Assert.Equal("</w:t><w:p> & {{partner}} {{title}}", DocxFixture.TextOf(filled));
    }

    [Fact]
    public void The_lines_of_a_value_stay_lines()
    {
        var filled = Fill(DocxFixture.Build(DocxFixture.Paragraph("{{title}}")), new Dictionary<string, string> { ["title"] = "перший\r\nдругий" });

        Assert.Equal("перший/другий", DocxFixture.TextOf(filled));
    }

    [Fact]
    public void Placeholders_are_found_once_and_broken_ones_are_named_as_they_stand()
    {
        var found = TemplateFiller.FindPlaceholders(DocxPackage.Read(DocxFixture.Build(
            DocxFixture.Paragraph("{{title}} {{TITLE}} {{номер}}") + DocxFixture.Paragraph("{{partner"))));

        Assert.Equal(["title", "{{номер}}", "{{partner"], found);
    }

    [Fact]
    public void An_unknown_placeholder_fills_nothing_in_and_is_named()
    {
        var refused = Assert.Throws<DomainException>(() => Fill(DocxFixture.Build(DocxFixture.Paragraph("{{title}} {{sum}}"))));

        Assert.Contains("«sum»", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_field_of_the_type_wins_over_a_common_one_of_the_same_key()
    {
        DocumentFieldDefinition[] own = [new("title", "Заголовок листа", DocumentFieldKind.Text, false, 50, [])];

        Assert.Equal("Заголовок листа", Assert.Single(TemplateFields.Of(own), static f => f.Key == "title").Label);
        Assert.Equal(["sum"], TemplateFields.Unknown(["title", "number", "signer5_name", "sum"], own));
    }

    [Fact]
    public void The_same_template_and_values_give_the_same_file()
    {
        var docx = DocxFixture.Build(DocxFixture.Paragraph("{{title}}"));

        Assert.Equal(Fill(docx), Fill(docx));
    }

    [Fact]
    public void A_file_with_macros_or_embedded_objects_is_refused()
    {
        var body = DocxFixture.Paragraph("текст");

        Assert.Contains("макроси", Refusal(DocxFixture.Build(body, more: ("word/vbaProject.bin", [1, 2, 3]))), StringComparison.Ordinal);
        Assert.Contains("макроси", Refusal(DocxFixture.Build(body, mainType: "application/vnd.ms-word.document.macroEnabled.main+xml")), StringComparison.Ordinal);
        Assert.Contains("макроси", Refusal(DocxFixture.Build(body, relations: Relation("oleObject", "embeddings/a.bin", external: false))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("image", "https://example.com/a.png")]
    [InlineData("hyperlink", "https://example.com/")]
    public void A_file_that_refers_outside_is_refused(string kind, string target)
        => Assert.Contains("поза файлом", Refusal(DocxFixture.Build(DocxFixture.Paragraph("текст"), relations: Relation(kind, target, external: true))), StringComparison.Ordinal);

    [Fact]
    public void A_field_that_reads_other_files_is_refused_however_it_is_split()
    {
        const string Field = "<w:p><w:r><w:instrText>INCLUDE</w:instrText></w:r><w:r><w:instrText>TEXT \"C:\\\\a.txt\"</w:instrText></w:r></w:p>";

        Assert.Contains("INCLUDETEXT", Refusal(DocxFixture.Build(Field)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_filled_control_is_no_longer_bound_to_a_property_of_the_file()
    {
        // Review R10-E05: the converter to PDF put the key back over the value.
        var bound = "<w:sdt><w:sdtPr><w:dataBinding w:xpath=\"/ns1:coreProperties[1]/ns0:title[1]\" w:storeItemID=\"{6C3C8BC8-F283-45AE-878A-BAB7291924A1}\"/><w:text/></w:sdtPr>"
            + $"<w:sdtContent>{DocxFixture.Paragraph("{{title}}")}</w:sdtContent></w:sdt>";

        var filled = Fill(DocxFixture.Build(bound));

        Assert.Equal("Наказ", DocxFixture.TextOf(filled));
        using var archive = new ZipArchive(new MemoryStream(filled), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(DocxFixture.Main)!.Open());
        Assert.DoesNotContain("dataBinding", reader.ReadToEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_in_the_strict_format_is_refused()
    {
        // Review R10-E06: its elements have other names, so nothing was filled in and no field refused.
        const string Types = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>";
        var text = $"<w:document xmlns:w=\"http://purl.oclc.org/ooxml/wordprocessingml/main\"><w:body>{DocxFixture.Paragraph("{{title}}")}</w:body></w:document>";
        var strict = DocxFixture.Zip(("[Content_Types].xml", Encoding.UTF8.GetBytes(Types)), (DocxFixture.Main, Encoding.UTF8.GetBytes(text)));

        Assert.Contains(".docx", Refusal(strict), StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_after_another_field_is_refused_and_a_hyperlink_is_not()
    {
        // Review R10-E07: the instructions of neighbouring fields stand with nothing between them.
        const string Page = "<w:p><w:r><w:instrText>PAGE</w:instrText></w:r></w:p>";
        const string Link = "<w:p><w:r><w:instrText>LINK Word.Document.12 \"C:\\\\a.docx\"</w:instrText></w:r></w:p>";
        const string Hyperlink = "<w:p><w:r><w:instrText>HYPERLINK \"https://example.com\"</w:instrText></w:r></w:p>";

        Assert.Contains("LINK", Refusal(DocxFixture.Build(Page + Link)), StringComparison.Ordinal);
        Assert.Equal("Наказ", DocxFixture.TextOf(Fill(DocxFixture.Build(Page + Hyperlink + DocxFixture.Paragraph("{{title}}")))).Trim());
    }

    [Fact]
    public void A_zip_bomb_and_too_many_parts_are_refused()
    {
        var body = DocxFixture.Paragraph("текст");
        var parts = Enumerable.Range(0, DocxPackage.MaxParts).Select(static i => ($"word/media/{i}.bin", new byte[] { 1 })).ToArray();

        Assert.Contains("надто великий", Refusal(DocxFixture.Build(body, more: ("word/media/a.bin", new byte[8 * 1024 * 1024]))), StringComparison.Ordinal);
        Assert.Contains("надто великий", Refusal(DocxFixture.Build(body, more: parts)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_deeply_nested_text_is_refused()
    {
        var nested = string.Concat(Enumerable.Repeat("<w:sdt>", DocxPackage.MaxDepth)) + string.Concat(Enumerable.Repeat("</w:sdt>", DocxPackage.MaxDepth));

        Assert.Contains("надто великий", Refusal(DocxFixture.Build(nested)), StringComparison.Ordinal);
    }

    [Fact]
    public void What_is_no_Word_file_is_refused()
    {
        Assert.Contains(".docx", Refusal("не архів"u8.ToArray()), StringComparison.Ordinal);
        Assert.Contains(".docx", Refusal(DocxFixture.Zip(("a.txt", [1]))), StringComparison.Ordinal);
        Assert.Contains(".docx", Refusal(DocxFixture.Build(string.Empty, more: ("../evil.xml", [1]))), StringComparison.Ordinal);
        Assert.Contains(".docx", Refusal(DocxFixture.Zip(("[Content_Types].xml", Encoding.UTF8.GetBytes("<!DOCTYPE a [<!ENTITY b \"c\">]><a>&b;</a>")))), StringComparison.Ordinal);
    }

    [Fact]
    public void An_address_that_ends_with_link_is_no_link_field()
    {
        const string Hyperlink = "<w:p><w:r><w:instrText>HYPERLINK \"https://example.com/permalink\"</w:instrText></w:r></w:p>";

        Assert.Empty(TemplateFiller.FindPlaceholders(DocxPackage.Read(DocxFixture.Build(Hyperlink))));
    }

    /// <summary>
    /// Fills a file in.
    /// </summary>
    /// <param name="docx">The template.</param>
    /// <param name="values">The values (those of the tests by default).</param>
    /// <returns>The filled file.</returns>
    private static byte[] Fill(byte[] docx, Dictionary<string, string>? values = null)
    {
        var package = DocxPackage.Read(docx);
        TemplateFiller.Fill(package, values ?? Values);
        return package.Write();
    }

    /// <summary>
    /// Why a file is no template.
    /// </summary>
    /// <param name="docx">The file.</param>
    /// <returns>The message.</returns>
    private static string Refusal(byte[] docx)
        => Assert.Throws<DomainException>(() => TemplateFiller.FindPlaceholders(DocxPackage.Read(docx))).Message;

    /// <summary>
    /// A relation of the main text.
    /// </summary>
    /// <param name="kind">Its kind.</param>
    /// <param name="target">What it names.</param>
    /// <param name="external">Whether that is outside the file.</param>
    /// <returns>The XML.</returns>
    private static string Relation(string kind, string target, bool external)
        => $"<Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/{kind}\" Target=\"{target}\"{(external ? " TargetMode=\"External\"" : string.Empty)}/>";
}
