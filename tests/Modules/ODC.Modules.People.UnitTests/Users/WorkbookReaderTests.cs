using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Spreadsheets;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// The first sheet of an uploaded workbook read without evaluating anything of it (audit WEB-01): formulas refused by
/// their cell, ranges the library would walk left out, the values shown as a spreadsheet shows them, and few files read
/// at once.
/// </summary>
public sealed class WorkbookReaderTests
{
    /// <summary>
    /// The longest a hostile workbook of a kilobyte may take.
    /// </summary>
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The spreadsheet service.
    /// </summary>
    private readonly UserSpreadsheet _spreadsheet = new();

    [Theory]
    [InlineData("<c r=\"A1\"><f>SUMPRODUCT(B1:XFD1048576)</f></c>", "A1")]
    [InlineData("<c r=\"A1\"><f>SUMPRODUCT(B1:XFD1048576)</f><v>1</v></c>", "A1")]
    [InlineData("<c r=\"A1\" t=\"str\"><v>Email</v></c><c><f>1+1</f></c>", "B1")]
    [InlineData("<c r=\"A1\"><f t=\"array\" ref=\"A1:XFD1048576\">1+1</f></c>", "A1")]
    [InlineData("<c r=\"C1\"><f t=\"shared\" ref=\"C1:C1048576\" si=\"0\">1+1</f></c>", "C1")]
    public void A_formula_refuses_the_file_naming_its_cell_and_is_never_evaluated(string cells, string cell)
    {
        var clock = Stopwatch.StartNew();

        var exception = Assert.Throws<InvalidDataException>(() => _spreadsheet.Read(Workbook($"<sheetData><row r=\"1\">{cells}</row></sheetData>"), SpreadsheetFormat.Xlsx));

        Assert.Equal($"Клітинка {cell} містить формулу. Збережіть файл зі значеннями замість формул і спробуйте ще раз.", exception.Message);
        Assert.True(clock.Elapsed < Soon, $"The refusal took {clock.Elapsed}.");
    }

    [Theory]
    [InlineData("<hyperlinks><hyperlink ref=\"A1:XFD1048576\" location=\"A1\"/></hyperlinks>")]
    [InlineData("<mergeCells><mergeCell ref=\"A3:XFD1048576\"/></mergeCells>")]
    public void A_range_over_the_whole_sheet_is_not_walked(string range)
    {
        var clock = Stopwatch.StartNew();

        var row = Assert.Single(_spreadsheet.Read(Workbook($"<sheetData>{Row(1, "Email", "Прізвище", "Ім'я")}{Row(2, "a@example.com", "Бондар", "Олег")}</sheetData>{range}"), SpreadsheetFormat.Xlsx));

        Assert.Equal(("a@example.com", "Бондар", "Олег"), (row.Email, row.LastName, row.FirstName));
        Assert.True(clock.Elapsed < Soon, $"The reading took {clock.Elapsed}.");
    }

    [Fact]
    public void Numbers_dates_flags_and_texts_read_as_a_spreadsheet_shows_them()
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

        // What the library itself reads from the same file is what the reader must show.
        using var file = new MemoryStream();
        workbook.SaveAs(file);
        using var saved = new XLWorkbook(file);
        var expected = saved.Worksheets.First().RangeUsed()!.Rows()
            .Select(static row => Enumerable.Range(1, 6).Select(column => row.Cell(column).GetFormattedString()).ToList())
            .ToList();
        file.Position = 0;

        var read = WorkbookReader.Read(file, 10, 10);

        Assert.Equal(expected, read);
        Assert.Equal(["00042", 0.5.ToString("0.0%", CultureInfo.CurrentCulture), "Жирний"], read[1][..3]);
        Assert.Equal("2026-12-22 14:05", read[0][4]);
    }

    [Fact]
    public void A_text_many_cells_share_does_not_multiply()
    {
        var cells = new StringBuilder("<sheetData>");
        for (var row = 1; row <= 1_000; row++)
        {
            cells.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\"><c t=\"s\"><v>0</v></c></row>");
        }

        var exception = Assert.Throws<InvalidDataException>(() => _spreadsheet.Read(Workbook(cells.Append("</sheetData>").ToString(), new string(' ', 30_000) + "x"), SpreadsheetFormat.Xlsx));

        Assert.Equal("У файлі Excel забагато даних. Розділіть його на кілька файлів.", exception.Message);
    }

    [Fact]
    public void A_table_of_shared_texts_is_bounded_before_any_cell_names_one()
    {
        // The table is read whole before the sheet: two million short texts and one more, which no cell names, are too
        // many whatever the sheet holds (security test of 2026-12-28).
        var exception = Assert.Throws<InvalidDataException>(() => _spreadsheet.Read(Workbook($"<sheetData>{Row(1, "a")}</sheetData>", sharedTexts: 2_000_001), SpreadsheetFormat.Xlsx));
        Assert.Equal("У файлі Excel забагато даних. Розділіть його на кілька файлів.", exception.Message);

        var read = WorkbookReader.Read(Workbook("<sheetData><row r=\"1\"><c t=\"s\"><v>999</v></c></row></sheetData>", sharedTexts: 1_000), 10, 10);
        Assert.Equal("3e7", Assert.Single(Assert.Single(read)));
    }

    [Fact]
    public void A_file_whose_first_sheet_is_empty_has_no_rows()
    {
        Assert.Empty(_spreadsheet.Read(Workbook("<sheetData><row r=\"1\"><c r=\"A1\"/></row></sheetData>"), SpreadsheetFormat.Xlsx));
    }

    [Fact]
    public async Task A_file_waits_for_its_turn_and_is_put_off_when_none_comes()
    {
        using var lane = new SpreadsheetLane(1, TimeSpan.FromMilliseconds(50));
        using var reading = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = Task.Run(
            () => lane.RunAsync(
                () =>
                {
                    started.Set();
                    reading.Wait(cancellationToken);
                    return "first";
                },
                cancellationToken),
            cancellationToken);
        started.Wait(cancellationToken);

        var second = await lane.RunAsync(static () => "second", cancellationToken);
        reading.Set();

        Assert.False(second.Entered);
        Assert.Equal((true, "first"), await first);

        // A reading that fails gives its turn back too.
        await Assert.ThrowsAsync<InvalidDataException>(() => lane.RunAsync<string>(static () => throw new InvalidDataException("x"), cancellationToken));
        Assert.Equal((true, "third"), await lane.RunAsync(static () => "third", cancellationToken));
    }

    /// <summary>
    /// A row of texts.
    /// </summary>
    /// <param name="number">The number of the row.</param>
    /// <param name="texts">The texts from the first column on.</param>
    /// <returns>The XML.</returns>
    private static string Row(int number, params string[] texts)
        => $"<row r=\"{number}\">{string.Concat(texts.Select(static text => $"<c t=\"inlineStr\"><is><t>{text}</t></is></c>"))}</row>";

    /// <summary>
    /// A workbook of one sheet written part by part, as no spreadsheet program would write it.
    /// </summary>
    /// <param name="content">The content of the sheet.</param>
    /// <param name="shared">The only shared text, if any.</param>
    /// <param name="sharedTexts">How many shared texts to write instead: each its own number in hexadecimal.</param>
    /// <returns>The file.</returns>
    private static MemoryStream Workbook(string content, string? shared = null, int sharedTexts = 0)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string type = "application/vnd.openxmlformats-officedocument.spreadsheetml";
        const string package = "http://schemas.openxmlformats.org/package/2006";
        var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part("[Content_Types].xml", $"<Types xmlns=\"{package}/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"{type}.sheet.main+xml\"/><Override PartName=\"/xl/sheet1.xml\" ContentType=\"{type}.worksheet+xml\"/><Override PartName=\"/xl/strings.xml\" ContentType=\"{type}.sharedStrings+xml\"/></Types>");
            Part("_rels/.rels", $"<Relationships xmlns=\"{package}/relationships\"><Relationship Id=\"r1\" Type=\"{relations}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Part("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{package}/relationships\"><Relationship Id=\"r1\" Type=\"{relations}/worksheet\" Target=\"sheet1.xml\"/><Relationship Id=\"r2\" Type=\"{relations}/sharedStrings\" Target=\"strings.xml\"/></Relationships>");
            Part("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{relations}\"><sheets><sheet name=\"S\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Part("xl/sheet1.xml", $"<worksheet xmlns=\"{main}\">{content}</worksheet>");
            if (sharedTexts == 0)
            {
                Part("xl/strings.xml", $"<sst xmlns=\"{main}\">{(shared is null ? string.Empty : $"<si><t xml:space=\"preserve\">{shared}</t></si>")}</sst>");
            }
            else
            {
                using var table = zip.CreateEntry("xl/strings.xml").Open();
                table.Write(Encoding.UTF8.GetBytes($"<sst xmlns=\"{main}\">"));
                for (var number = 0; number < sharedTexts; number++)
                {
                    table.Write(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<si><t>{number:x}</t></si>")));
                }

                table.Write("</sst>"u8);
            }

            void Part(string name, string xml)
            {
                using var part = zip.CreateEntry(name).Open();
                part.Write(Encoding.UTF8.GetBytes(xml));
            }
        }

        file.Position = 0;
        return file;
    }
}
