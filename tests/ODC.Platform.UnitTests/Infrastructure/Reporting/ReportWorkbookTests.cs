using System.Drawing;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Processing.Core.Workbooks;

namespace ODC.Platform.UnitTests.Infrastructure.Reporting;

/// <summary>
/// The workbook of the report service, read back by the library and by the cabinet's own reader of imports.
/// </summary>
public sealed class ReportWorkbookTests
{
    [Fact]
    public async Task Cells_have_their_own_types_and_formats()
    {
        using var desk = new ReportDesk();

        using var workbook = Open(await desk.WriteAsync(ReportSamples.Register(7), ReportFormat.Xlsx));

        var sheet = workbook.Worksheets.First();
        Assert.Equal("Реєстр документів", sheet.Name);
        Assert.Equal("Номер", sheet.Cell("A1").GetText());
        Assert.Equal((XLDataType.Text, "2026/000007"), (sheet.Cell("A8").DataType, sheet.Cell("A8").GetText()));
        Assert.Equal((XLDataType.Number, 8641.5), (sheet.Cell("E8").DataType, sheet.Cell("E8").GetDouble()));
        Assert.Equal((XLDataType.Number, 2d), (sheet.Cell("F8").DataType, sheet.Cell("F8").GetDouble()));
        Assert.Equal((XLDataType.DateTime, new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Unspecified)), (sheet.Cell("G8").DataType, sheet.Cell("G8").GetDateTime()));
        Assert.Equal(new DateTime(2026, 12, 29, 7, 5, 0, DateTimeKind.Unspecified), sheet.Cell("H8").GetDateTime(), TimeSpan.FromSeconds(1));
        Assert.Equal("dd.mm.yyyy", sheet.Cell("G8").Style.NumberFormat.Format);
        Assert.Equal("dd.mm.yyyy hh:mm", sheet.Cell("H8").Style.NumberFormat.Format);
        Assert.Equal(4, sheet.Cell("E8").Style.NumberFormat.NumberFormatId);
        Assert.True(sheet.Cell("E2").IsEmpty());
    }

    [Fact]
    public async Task The_heading_is_black_frozen_filtered_and_repeated_in_print()
    {
        using var desk = new ReportDesk();

        using var workbook = Open(await desk.WriteAsync(ReportSamples.Register(7), ReportFormat.Xlsx));

        var sheet = workbook.Worksheets.First();
        var heading = sheet.Cell("A1").Style;
        Assert.Equal((Color.Black.ToArgb(), Color.White.ToArgb(), true), (heading.Fill.BackgroundColor.Color.ToArgb(), heading.Font.FontColor.Color.ToArgb(), heading.Font.Bold));
        Assert.Equal("Manrope", heading.Font.FontName);
        Assert.Equal(1, sheet.SheetView.SplitRow);
        Assert.Equal("A1:H8", sheet.AutoFilter.Range.RangeAddress.ToString());
        Assert.Equal((1, 1), (sheet.PageSetup.FirstRowToRepeatAtTop, sheet.PageSetup.LastRowToRepeatAtTop));
        Assert.Equal((XLPageOrientation.Landscape, XLPaperSize.A4Paper, 1), (sheet.PageSetup.PageOrientation, sheet.PageSetup.PaperSize, sheet.PageSetup.PagesWide));
        Assert.Contains("Сторінка", sheet.PageSetup.Footer.Right.GetText(XLHFOccurrence.OddPages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_second_sheet_says_where_the_file_comes_from()
    {
        using var desk = new ReportDesk();

        using var workbook = Open(await desk.WriteAsync(ReportSamples.Register(7), ReportFormat.Xlsx));

        var about = workbook.Worksheet(2);
        var facts = about.RowsUsed().ToDictionary(static row => row.Cell(1).IsEmpty() ? row.RowNumber().ToString(CultureInfo.InvariantCulture) : row.Cell(1).GetText(), static row => row.Cell(2).GetText());
        Assert.Equal("Про файл", about.Name);
        Assert.Contains("Кабінет організаційних документів", facts.Values);
        Assert.Equal("Фонд «Приклад»", facts["Організація"]);
        Assert.Equal("29.12.2026, 14:05 за Києвом", facts["Сформовано"]);
        Assert.Equal("Олена Коваль", facts["Ким сформовано"]);
        Assert.Equal("7", facts["Рядків у таблиці"]);
        Assert.Equal("Підписано", facts["Стан"]);
        Assert.Equal(("Реєстр документів", "Кабінет організаційних документів", "Фонд «Приклад»"), (workbook.Properties.Title, workbook.Properties.Author, workbook.Properties.Company));
    }

    [Fact]
    public async Task A_list_longer_than_a_sheet_goes_on_on_the_next_ones()
    {
        using var desk = new ReportDesk(divided: new ReportFileLimits(SheetRows: 4));

        using var workbook = Open(await desk.WriteAsync(ReportSamples.Register(10), ReportFormat.Xlsx));

        Assert.Equal(["1. Реєстр документів", "2. Реєстр документів", "3. Реєстр документів", "Про файл"], workbook.Worksheets.Select(static s => s.Name));
        Assert.Equal([5, 5, 3], workbook.Worksheets.Take(3).Select(static s => s.LastRowUsed()!.RowNumber()));
        Assert.All(workbook.Worksheets.Take(3), static sheet =>
        {
            Assert.Equal("Номер", sheet.Cell("A1").GetText());
            Assert.Equal(1, sheet.SheetView.SplitRow);
            Assert.Equal((1, 1), (sheet.PageSetup.FirstRowToRepeatAtTop, sheet.PageSetup.LastRowToRepeatAtTop));
            Assert.Equal($"A1:H{sheet.LastRowUsed()!.RowNumber()}", sheet.AutoFilter.Range.RangeAddress.ToString());
        });
        Assert.Equal(("2026/000005", "2026/000010"), (workbook.Worksheet(2).Cell("A2").GetText(), workbook.Worksheet(3).Cell("A3").GetText()));
    }

    [Fact]
    public async Task A_template_is_read_by_the_import_and_names_nobody()
    {
        using var desk = new ReportDesk();

        var file = await desk.WriteAsync(ReportSamples.Template(), ReportFormat.Xlsx);

        using var stream = new MemoryStream(file);
        var read = TableReader.Read(stream, TableKind.Xlsx, 100, 20);
        Assert.Equal(TableVerdict.Read, read.Verdict);
        Assert.Equal(["Прізвище", "Ім'я", "Електронна пошта", "Телефон", "Дата початку"], read.Table!.Rows[0]);
        Assert.Equal(["Коваль", "Олена", "olena.koval@example.org", "+380 50 123 45 67", "01.12.2026"], read.Table.Rows[1]);
        using var workbook = Open(file);
        Assert.Equal("Інструкція", workbook.Worksheet(2).Name);
        var parts = string.Concat(Parts(file).Values);
        Assert.DoesNotContain("Олена Коваль", parts, StringComparison.Ordinal);
        Assert.DoesNotContain("29.12.2026", parts, StringComparison.Ordinal);
        Assert.DoesNotContain("dcterms:created", parts, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_of_more_than_twenty_six_columns_names_them_rightly()
    {
        using var desk = new ReportDesk();
        var columns = Enumerable.Range(1, 60).Select(static n => new ReportColumn($"Стовпець {n}")).ToList();
        var table = new ReportTable("Широка", columns, [[.. Enumerable.Range(1, 60).Select(static n => (object?)$"v{n}")]], []);

        using var workbook = Open(await desk.WriteAsync(table, ReportFormat.Xlsx));

        var sheet = workbook.Worksheets.First();
        Assert.Equal("A1:BH2", sheet.AutoFilter.Range.RangeAddress.ToString());
        Assert.Equal(("v27", "v53", "v60"), (sheet.Cell("AA2").GetText(), sheet.Cell("BA2").GetText(), sheet.Cell("BH2").GetText()));
    }

    [Theory]
    [InlineData(1, "A")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(52, "AZ")]
    [InlineData(702, "ZZ")]
    [InlineData(703, "AAA")]
    public void Columns_are_named_as_a_spreadsheet_names_them(int number, string letters)
        => Assert.Equal(letters, ReportWorkbookSheet.ColumnOf(number));

    [Fact]
    public async Task What_a_person_typed_is_a_text_and_never_a_formula()
    {
        using var desk = new ReportDesk();
        string[] values = ["=1+1", "+380501234567", "@SUM(A1)", "007", "_x0041_", "a\u0001b\r\nc", "<c>&\"'", "\ud83d\ude00 \ud83d", new('я', 40_000)];
        var table = new ReportTable("Небезпечна [таблиця]: */?", [new ReportColumn("Текст"), new ReportColumn("Код", ReportColumnKind.Code)], [.. values.Select(static v => (IReadOnlyList<object?>)[v, v])], []);

        var file = await desk.WriteAsync(table, ReportFormat.Xlsx);

        Assert.DoesNotContain("<f>", Parts(file)["xl/worksheets/sheet1.xml"], StringComparison.Ordinal);
        using var stream = new MemoryStream(file);
        var rows = TableReader.Read(stream, TableKind.Xlsx, 100, 20).Table!.Rows;
        string[] expected = ["=1+1", "+380501234567", "@SUM(A1)", "007", "_x0041_", "ab\nc", "<c>&\"'", "\ud83d\ude00 \ufffd", new('я', 32_767)];
        Assert.Equal(expected, rows.Skip(1).Select(static row => row[0]));
        Assert.Equal(expected, rows.Skip(1).Select(static row => row[1]));
    }

    /// <summary>
    /// Opens a workbook.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The workbook.</returns>
    private static XLWorkbook Open(byte[] file) => new(new MemoryStream(file));

    /// <summary>
    /// Reads the parts of a workbook.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The texts by the names of the parts.</returns>
    private static Dictionary<string, string> Parts(byte[] file)
    {
        using var archive = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(static e => e.FullName, static e =>
        {
            using var reader = new StreamReader(e.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        });
    }
}
