using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using ODC.Processing.Core.Workbooks;

namespace ODC.Platform.UnitTests.Infrastructure.Spreadsheets;

/// <summary>
/// An uploaded table read without evaluating anything of it (audit WEB-01), in whichever process: formulas refused by their
/// cell, ranges the library would walk left out, hidden data named instead of read, the values shown as a spreadsheet shows
/// them, and every size bounded.
/// </summary>
public sealed class TableReaderTests
{
    /// <summary>
    /// The longest a hostile workbook of a kilobyte may take.
    /// </summary>
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("<c r=\"A1\"><f>SUMPRODUCT(B1:XFD1048576)</f></c>", "A1")]
    [InlineData("<c r=\"A1\"><f>SUMPRODUCT(B1:XFD1048576)</f><v>1</v></c>", "A1")]
    [InlineData("<c r=\"A1\" t=\"str\"><v>Email</v></c><c><f>1+1</f></c>", "B1")]
    [InlineData("<c r=\"A1\"><f t=\"array\" ref=\"A1:XFD1048576\">1+1</f></c>", "A1")]
    [InlineData("<c r=\"C1\"><f t=\"shared\" ref=\"C1:C1048576\" si=\"0\">1+1</f></c>", "C1")]
    public void A_formula_refuses_the_file_naming_its_cell_and_is_never_evaluated(string cells, string cell)
    {
        var clock = Stopwatch.StartNew();

        var outcome = Xlsx(RawWorkbook.Of($"<sheetData><row r=\"1\">{cells}</row></sheetData>"));

        Assert.Equal((TableVerdict.Formula, cell), (outcome.Verdict, outcome.Cell));
        Assert.Null(outcome.Table);
        Assert.True(clock.Elapsed < Soon, $"The refusal took {clock.Elapsed}.");
    }

    [Theory]
    [InlineData("<hyperlinks><hyperlink ref=\"A1:XFD1048576\" location=\"A1\"/></hyperlinks>")]
    [InlineData("<mergeCells><mergeCell ref=\"A3:XFD1048576\"/></mergeCells>")]
    public void A_range_over_the_whole_sheet_is_not_walked(string range)
    {
        var clock = Stopwatch.StartNew();

        var table = Read(Xlsx(RawWorkbook.Of($"<sheetData>{RawWorkbook.Row(1, "Email", "Прізвище")}{RawWorkbook.Row(2, "a@example.com", "Бондар")}</sheetData>{range}")));

        Assert.Equal([["Email", "Прізвище"], ["a@example.com", "Бондар"]], table.Rows);
        Assert.True(clock.Elapsed < Soon, $"The reading took {clock.Elapsed}.");
    }

    [Fact]
    public void Numbers_dates_flags_and_texts_read_as_a_spreadsheet_shows_them_in_the_cabinet()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Дані");
        sheet.Cell(2, 2).Value = "текст";
        sheet.Cell(2, 3).Value = 1234567899;
        sheet.Cell(2, 4).Value = 380501234567.5;
        sheet.Cell(2, 5).Value = new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Unspecified);
        sheet.Cell(2, 6).Value = new DateTime(2026, 12, 22, 14, 5, 0, DateTimeKind.Unspecified);
        sheet.Cell(2, 6).Style.NumberFormat.Format = "yyyy-mm-dd hh:mm";
        sheet.Cell(2, 7).Value = true;
        sheet.Cell(3, 2).Value = 42;
        sheet.Cell(3, 2).Style.NumberFormat.Format = "00000";
        sheet.Cell(3, 3).Value = 0.5;
        sheet.Cell(3, 3).Style.NumberFormat.Format = "0.0%";
        sheet.Cell(3, 4).GetRichText().AddText("Жир").SetBold().AddText("ний");
        sheet.Cell(3, 5).Value = XLError.NoValueAvailable;
        sheet.Cell(3, 6).Value = new TimeSpan(8, 30, 0);

        // What the library itself reads from the same file is what the reader must show, whatever language the thread has.
        using var file = new MemoryStream();
        workbook.SaveAs(file);
        using var saved = new XLWorkbook(file);
        var ukrainian = CultureInfo.GetCultureInfo("uk-UA");
        var expected = saved.Worksheets.First().RangeUsed()!.Rows()
            .Select(row => Enumerable.Range(1, 6).Select(column => row.Cell(column).GetFormattedString(ukrainian)).ToList())
            .ToList();
        var before = CultureInfo.CurrentCulture;
        TableRows table;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            table = Read(Xlsx(file.ToArray()));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        Assert.Equal(2, table.FirstRow);
        Assert.Equal(expected, table.Rows);
        Assert.Equal(["00042", 0.5.ToString("0.0%", ukrainian), "Жирний"], table.Rows[1].Take(3));
        Assert.Equal("2026-12-22 14:05", table.Rows[0][4]);
    }

    [Fact]
    public void A_text_many_cells_share_does_not_multiply()
    {
        var cells = new StringBuilder("<sheetData>");
        for (var row = 1; row <= 1_000; row++)
        {
            cells.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\"><c t=\"s\"><v>0</v></c></row>");
        }

        Assert.Equal(TableVerdict.TooLarge, Xlsx(RawWorkbook.Of(cells.Append("</sheetData>").ToString(), new string(' ', 30_000) + "x")).Verdict);
    }

    [Fact]
    public void A_table_of_shared_texts_is_bounded_before_any_cell_names_one()
    {
        // The table is read whole before the sheet: a million short texts and one more, which no cell names, are too many
        // whatever the sheet holds (security test of 2026-12-28).
        Assert.Equal(TableVerdict.TooLarge, Xlsx(RawWorkbook.Of($"<sheetData>{RawWorkbook.Row(1, "a")}</sheetData>", sharedTexts: 1_000_001)).Verdict);

        var table = Read(Xlsx(RawWorkbook.Of("<sheetData><row r=\"1\"><c t=\"s\"><v>999</v></c></row></sheetData>", sharedTexts: 1_000)));
        Assert.Equal("3e7", Assert.Single(Assert.Single(table.Rows)));
    }

    [Fact]
    public void A_file_whose_first_sheet_is_empty_has_no_rows_hidden_or_not()
    {
        const string empty = "<sheetData><row r=\"1\"><c r=\"A1\"/></row></sheetData>";

        Assert.Empty(Read(Xlsx(RawWorkbook.Of(empty))).Rows);
        Assert.Empty(Read(Xlsx(RawWorkbook.Of(empty, state: "hidden"))).Rows);
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("veryHidden")]
    public void Data_in_a_hidden_sheet_is_not_read_behind_the_persons_back(string state)
        => Assert.Equal(TableVerdict.HiddenSheet, Xlsx(RawWorkbook.Of($"<sheetData>{RawWorkbook.Row(1, "a")}</sheetData>", state: state)).Verdict);

    [Theory]
    [InlineData("", "hidden=\"1\"")]
    [InlineData("", "hidden=\"true\"")]
    [InlineData("", "ht=\"0\" customHeight=\"1\"")]
    [InlineData("<cols><col min=\"2\" max=\"2\" width=\"9\" hidden=\"1\"/></cols>", "")]
    [InlineData("<cols><col min=\"2\" max=\"5\" width=\"0\" customWidth=\"1\"/></cols>", "")]
    public void Data_in_a_hidden_row_or_column_refuses_the_file(string columns, string row)
        => Assert.Equal(TableVerdict.HiddenCells, Xlsx(RawWorkbook.Of($"{columns}<sheetData>{RawWorkbook.Row(1, "a", "b")}{RawWorkbook.RowWith(2, row, "c", "d")}</sheetData>")).Verdict);

    [Fact]
    public void Hidden_rows_and_columns_without_data_refuse_nothing()
    {
        // A spreadsheet hides whatever lies beside a table without the person thinking of it.
        var table = Read(Xlsx(RawWorkbook.Of($"<cols><col min=\"4\" max=\"16384\" width=\"0\" hidden=\"1\"/></cols><sheetData>{RawWorkbook.Row(1, "a")}<row r=\"2\" hidden=\"1\"><c r=\"A2\"/></row></sheetData>")));

        Assert.Equal([["a"]], table.Rows);
    }

    [Fact]
    public void A_workbook_that_unpacks_into_too_much_is_refused_before_it_is_opened()
    {
        using var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var part = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal).Open();
            part.Write(new byte[4 * 1024 * 1024]);
        }

        Assert.Equal(TableVerdict.TooLarge, Xlsx(package.ToArray()).Verdict);
    }

    [Theory]
    [InlineData("<c r=\"A1048576\" t=\"str\"><v>x</v></c>", TableVerdict.TooWide)]
    [InlineData("<c r=\"XFD1\" t=\"str\"><v>x</v></c>", TableVerdict.TooWide)]
    [InlineData("<c r=\"ZZZZ1\" t=\"str\"><v>x</v></c>", TableVerdict.Unreadable)]
    [InlineData("<c r=\"A0\" t=\"str\"><v>x</v></c>", TableVerdict.Unreadable)]
    public void A_cell_far_away_or_nowhere_refuses_the_sheet_instead_of_being_walked_to(string cell, TableVerdict verdict)
        => Assert.Equal(verdict, Xlsx(RawWorkbook.Of($"<sheetData><row r=\"1\">{cell}</row></sheetData>")).Verdict);

    [Fact]
    public void Elements_deep_in_each_other_and_a_file_that_is_no_workbook_are_refused_as_unreadable()
    {
        var deep = string.Concat(Enumerable.Repeat("<ext>", 5_000)) + string.Concat(Enumerable.Repeat("</ext>", 5_000));

        Assert.Equal(TableVerdict.Unreadable, Xlsx(RawWorkbook.Of($"<sheetData>{RawWorkbook.Row(1, "a")}</sheetData>{deep}")).Verdict);
        Assert.Equal(TableVerdict.Unreadable, Xlsx("not a workbook"u8.ToArray()).Verdict);
        Assert.Equal(TableVerdict.Unreadable, Xlsx([]).Verdict);
    }

    [Theory]
    [InlineData(",")]
    [InlineData(";")]
    [InlineData("\t")]
    [InlineData("|")]
    public void A_CSV_file_is_read_whatever_separates_its_fields(string separator)
    {
        var text = string.Join(separator, "email", "last name", "role") + "\n" + string.Join(separator, "a@example.com", "Бондар", "employee") + "\n";

        Assert.Equal([["email", "last name", "role"], ["a@example.com", "Бондар", "employee"]], Read(Csv(Encoding.UTF8.GetBytes(text))).Rows);
    }

    [Fact]
    public void A_CSV_file_is_read_with_quoted_fields_and_the_marks_of_its_encoding()
    {
        const string text = "Email;Посада\r\nа@example.com;\"Начальник; \"\"старший\"\"\"\r\n;\r\nb@example.com;Їжак\r\n";
        IReadOnlyList<string>[] expected = [["Email", "Посада"], ["а@example.com", "Начальник; \"старший\""], [string.Empty, string.Empty], ["b@example.com", "Їжак"]];

        foreach (var encoding in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            var table = Read(Csv([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]));
            Assert.Equal(1, table.FirstRow);
            Assert.Equal(expected, table.Rows);
        }

        Assert.Empty(Read(Csv([])).Rows);
    }

    [Fact]
    public void A_CSV_file_with_too_many_records_or_fields_is_refused()
    {
        Assert.Equal(TableVerdict.TooManyRows, Csv(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("a;b\n", 11)))).Verdict);
        Assert.Equal(10, Read(Csv(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("a;b\n", 10))))).Rows.Count);
        Assert.Equal(TableVerdict.TooWide, Csv(Encoding.UTF8.GetBytes("a;b;c;d;e;f;g;h;i;j;k\n")).Verdict);

        // Separators a spreadsheet leaves at the end of a record hold nothing.
        Assert.Equal(["a"], Read(Csv(Encoding.UTF8.GetBytes("a;;;;;;;;;;;;\n"))).Rows[0].Where(static text => text.Length > 0));
    }

    [Fact]
    public void Whatever_a_cell_holds_leaves_the_reader_as_proper_text()
    {
        // U+0000 no database keeps; half of a pair is no Unicode, and the answer of the service could not hold it.
        var table = Read(Xlsx(RawWorkbook.Of("<sheetData><row r=\"1\"><c t=\"inlineStr\"><is><t>a_x0000_b_xD800_c</t></is></c></row></sheetData>")));

        Assert.Equal("ab\uFFFDc", Assert.Single(Assert.Single(table.Rows)));
    }

    [Fact]
    public void One_text_of_countless_runs_is_refused_before_the_library_loads_it()
    {
        var padding = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12_000));
        var runs = string.Concat(Enumerable.Repeat("<r/>", 450_000));

        var outcome = Xlsx(RawWorkbook.Of($"<sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is>{runs}</is></c></row>{RawWorkbook.Row(2, padding)}</sheetData>"));

        Assert.Equal(TableVerdict.TooLarge, outcome.Verdict);
    }

    /// <summary>
    /// Reads a workbook of at most a thousand rows.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>What became of it.</returns>
    private static TableOutcome Xlsx(byte[] file) => ReadTable(file, TableKind.Xlsx, 1_000);

    /// <summary>
    /// Reads a CSV file of at most ten records.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>What became of it.</returns>
    private static TableOutcome Csv(byte[] file) => ReadTable(file, TableKind.Csv, 10);

    /// <summary>
    /// Reads a file of at most ten columns.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="kind">How it is written.</param>
    /// <param name="maxRows">The most rows.</param>
    /// <returns>What became of it.</returns>
    private static TableOutcome ReadTable(byte[] file, TableKind kind, int maxRows)
    {
        using var content = new MemoryStream(file);
        return TableReader.Read(content, kind, maxRows, 10);
    }

    /// <summary>
    /// The rows of a table that was read.
    /// </summary>
    /// <param name="outcome">What became of it.</param>
    /// <returns>The rows.</returns>
    private static TableRows Read(TableOutcome outcome)
    {
        Assert.Equal(TableVerdict.Read, outcome.Verdict);
        Assert.NotNull(outcome.Table);
        return outcome.Table;
    }
}
