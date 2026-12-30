using System.Text;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Infrastructure.Spreadsheets;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// The table of the users the cabinet writes: what was exported is imported again, a phone and a number keep every digit,
/// and nothing a person typed becomes a formula.
/// </summary>
public sealed class UserTableTests
{
    [Theory]
    [InlineData(SpreadsheetFormat.Csv)]
    [InlineData(SpreadsheetFormat.Xlsx)]
    public async Task An_export_reads_back_as_the_same_rows(SpreadsheetFormat format)
    {
        UserSheetRow[] rows =
        [
            new(0, "ivan@example.com", "Петренко", "Іван", "Олегович", "+380501234567", "SALES", "head", "Начальник відділу; продажі", "активний", "0234567899"),
            new(0, "olena@example.com", "Коваль", "Олена", null, null, "HR", "employee", "Інспектор \"А\"", "заблокований"),
        ];

        var read = await ReadAsync(Write(rows, format), format);

        Assert.Equal([rows[0] with { RowNumber = 2 }, rows[1] with { RowNumber = 3 }], read);
    }

    [Fact]
    public void A_CSV_export_opens_in_Excel_with_a_byte_order_mark_and_semicolons()
    {
        var bytes = Write([new(0, "a@example.com", "Бондар", "Олег", null, null, null, null, null, null)], SpreadsheetFormat.Csv);

        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("\"Email\";\"Прізвище\";\"Ім'я\";\"По батькові\";\"Телефон\";\"Код підрозділу\";\"Код ролі\";\"Посада\";\"Статус\";\"РНОКПП\"", lines[0]);
        Assert.Equal("\"a@example.com\";\"Бондар\";\"Олег\";\"\";\"\";\"\";\"\";\"\";\"\";\"\"", lines[1]);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://evil\")", "'=HYPERLINK(\"http://evil\")")]
    [InlineData("+cmd", "'+cmd")]
    [InlineData("＝1+1", "'＝1+1")]
    [InlineData("Іван,=1+1", "Іван,'=1+1")]
    [InlineData("a,\"=1\"", "a,\"'=1\"")]
    [InlineData("Коваль-Петренко", "Коваль-Петренко")]
    public async Task A_CSV_export_neutralizes_cells_that_spreadsheets_would_evaluate(string value, string expected)
    {
        var bytes = Write([new(0, "a@example.com", value, "Олег", null, value, null, null, null, null)], SpreadsheetFormat.Csv);

        var read = Assert.Single(await ReadAsync(bytes, SpreadsheetFormat.Csv));
        Assert.Equal((expected, expected), (read.LastName, read.PhoneNumber));
    }

    [Theory]
    [InlineData(',')]
    [InlineData(';')]
    [InlineData('\t')]
    [InlineData('|')]
    public void No_field_of_a_CSV_export_begins_a_formula_whatever_separates_the_fields(char separator)
    {
        string[] values = ["Іван,=1+1", "＝1+1", "a;=1", "a,\"=1\"", "\"=1", "x\t=1", "y| @SUM(A1)", ",\"\"+1", "\n=1"];
        var rows = values.Select(static value => new UserSheetRow(0, "a@example.com", value, "Олег", null, null, null, null, value, null));
        var text = Encoding.UTF8.GetString(Write(rows, SpreadsheetFormat.Csv)[3..]);

        // The crudest reading: every separator splits, whatever the quotes say.
        var fields = text.Split([separator, '\r', '\n']).Select(static field => field.Trim(' ', '"', '\t'));

        Assert.DoesNotContain(fields, static field => field.Length > 0 && "=+-@＝＋－＠".Contains(field[0], StringComparison.Ordinal));
    }

    /// <summary>
    /// Writes the table as the cabinet does.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="format">The format.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Write(IEnumerable<UserSheetRow> rows, SpreadsheetFormat format)
    {
        var table = UserTable.Of("Користувачі", [.. rows.Select(UserTable.RowOf)], [new ReportFact("Стан", "Активні")]);
        using var output = new MemoryStream();
        if (format == SpreadsheetFormat.Csv)
        {
            ReportCsv.Write(output, table, TestContext.Current.CancellationToken);
        }
        else
        {
            ReportWorkbook.Write(output, table, new ReportOrigin("Організація", "Людина", new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero)), new ReportFileLimits().SheetRows, TestContext.Current.CancellationToken);
        }

        return output.ToArray();
    }

    /// <summary>
    /// Reads a file as the import does.
    /// </summary>
    /// <param name="bytes">The file.</param>
    /// <param name="format">The format.</param>
    /// <returns>The rows.</returns>
    private static async Task<IReadOnlyList<UserSheetRow>> ReadAsync(byte[] bytes, SpreadsheetFormat format)
    {
        using var lane = new SpreadsheetLane();
        using var content = new MemoryStream(bytes);
        return (await new UserSpreadsheet(new LocalTableReader(lane)).ReadAsync(content, bytes.Length, format, TestContext.Current.CancellationToken)).Ok();
    }
}
