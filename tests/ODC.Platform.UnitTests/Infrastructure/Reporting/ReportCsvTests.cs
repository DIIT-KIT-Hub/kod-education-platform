using System.Text;
using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Platform.UnitTests.Infrastructure.Reporting;

/// <summary>
/// The CSV of the report service.
/// </summary>
public sealed class ReportCsvTests
{
    [Fact]
    public async Task It_has_a_mark_quotes_and_the_values_of_the_table_alone()
    {
        using var desk = new ReportDesk();

        var file = await desk.WriteAsync(ReportSamples.Register(7), ReportFormat.Csv);

        Assert.Equal(Encoding.UTF8.GetPreamble(), file[..3]);
        var lines = Encoding.UTF8.GetString(file[3..]).Split("\r\n");
        Assert.Equal(9, lines.Length);
        Assert.Equal(string.Empty, lines[^1]);
        Assert.Equal("\"Номер\";\"Назва документа\";\"Вид\";\"Автор\";\"Сума, грн\";\"Підписів\";\"Строк\";\"Створено\"", lines[0]);
        Assert.Equal("\"2026/000001\";\"Наказ про відрядження № 1\";\"Наказ\";\"Петренко Євген\";\"\";\"1\";\"02.12.2026\";\"29.12.2026 13:05\"", lines[1]);
        Assert.Contains("\"8641,50\"", lines[7], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_formula_is_neutralized_and_a_phone_or_a_number_stays()
    {
        using var desk = new ReportDesk();
        var table = new ReportTable(
            "Файл",
            [new ReportColumn("=Назва"), new ReportColumn("Телефон", ReportColumnKind.Code), new ReportColumn("Число", ReportColumnKind.Number), new ReportColumn("Сума", ReportColumnKind.Money)],
            [["=1+1", "+380 (50) 123-45-67", -5, -1.5m], ["а;=2", "+380+HYPERLINK(1)", 3L, 2m], ["«\"лапки\"»", "+", null, null], ["+380501234567", "-1", 0, 0m]],
            []);

        var lines = Encoding.UTF8.GetString((await desk.WriteAsync(table, ReportFormat.Csv))[3..]).Split("\r\n");

        string[] expected =
        [
            "\"'=Назва\";\"Телефон\";\"Число\";\"Сума\"",
            "\"'=1+1\";\"+380 (50) 123-45-67\";\"-5\";\"-1,50\"",
            "\"а;'=2\";\"'+380+HYPERLINK(1)\";\"3\";\"2,00\"",
            "\"«\"\"лапки\"\"»\";\"'+\";\"\";\"\"",
            "\"'+380501234567\";\"'-1\";\"0\";\"0,00\"",
            string.Empty,
        ];
        Assert.Equal(expected, lines);
    }
}
