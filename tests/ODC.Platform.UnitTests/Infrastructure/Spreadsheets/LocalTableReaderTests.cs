using System.Text;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Spreadsheets;

/// <summary>
/// Uploaded tables read in the cabinet's own process: few at once, and every refusal in words the person can act on.
/// </summary>
public sealed class LocalTableReaderTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_refusal_says_what_to_do_with_the_file()
    {
        var two = $"<sheetData>{RawWorkbook.Row(1, "a", "b")}</sheetData>";

        Assert.Equal("Не вдалося прочитати файл XLSX. Переконайтеся, що це коректна книга Excel.", await RefusalAsync("nothing"u8.ToArray(), TableFormat.Xlsx));
        Assert.Equal("Аркуш завеликий: дозволено до 3 рядків і 1 стовпців (перевірте, чи немає даних у далеких клітинках).", await RefusalAsync(RawWorkbook.Of(two), TableFormat.Xlsx, 3, 1));
        Assert.Equal("Файл містить більше 2 рядків.", await RefusalAsync("a\na\na\na\n"u8.ToArray(), TableFormat.Csv, 3));
        Assert.Equal("Клітинка B7 містить формулу. Збережіть файл зі значеннями замість формул і спробуйте ще раз.", await RefusalAsync(RawWorkbook.Of("<sheetData><row r=\"7\"><c r=\"B7\"><f>1</f></c></row></sheetData>"), TableFormat.Xlsx));
        Assert.Equal("Перший аркуш файлу прихований. Покажіть його або видаліть і спробуйте ще раз.", await RefusalAsync(RawWorkbook.Of(two, state: "hidden"), TableFormat.Xlsx));
        Assert.Equal("Файл містить приховані рядки або стовпці. Покажіть їх або видаліть і спробуйте ще раз.", await RefusalAsync(RawWorkbook.Of($"<sheetData>{RawWorkbook.RowWith(1, "hidden=\"1\"", "a")}</sheetData>"), TableFormat.Xlsx));
        Assert.Equal("У файлі Excel забагато даних. Розділіть його на кілька файлів.", await RefusalAsync(RawWorkbook.Of(two, new string('a', 8_000_001)), TableFormat.Xlsx));

        var record = string.Join(';', Enumerable.Repeat(new string('a', 90_000), 10)) + "\n";
        Assert.Equal("У файлі CSV забагато даних. Розділіть його на кілька файлів.", await RefusalAsync(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(record, 10))), TableFormat.Csv));
    }

    [Fact]
    public async Task The_rows_keep_their_numbers_in_the_file()
    {
        using var lane = new SpreadsheetLane();
        using var content = new MemoryStream(RawWorkbook.Of($"<sheetData>{RawWorkbook.Row(4, "Email")}{RawWorkbook.Row(6, "a@example.com")}</sheetData>"));

        var table = (await new LocalTableReader(lane).ReadAsync(content, content.Length, TableFormat.Xlsx, 10, 10, Token)).Ok();

        Assert.Equal([["Email"], [string.Empty], ["a@example.com"]], table.Rows);
        Assert.Equal(6, table.NumberOf(2));
        Assert.Equal(2, table.FindHeader(static row => row.Contains("a@example.com")));
        Assert.Equal(0, table.FindHeader(static _ => false));
    }

    [Fact]
    public async Task A_file_waits_for_its_turn_and_is_put_off_when_none_comes()
    {
        using var lane = new SpreadsheetLane(1, TimeSpan.FromMilliseconds(50));
        using var reading = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var first = Task.Run(
            () => lane.RunAsync(
                () =>
                {
                    started.Set();
                    reading.Wait(Token);
                    return "first";
                },
                Token),
            Token);
        started.Wait(Token);

        using var content = new MemoryStream("a\n"u8.ToArray());
        var second = await new LocalTableReader(lane).ReadAsync(content, content.Length, TableFormat.Csv, 10, 10, Token);
        reading.Set();

        Assert.Equal(ErrorType.Unavailable, second.Failure());
        Assert.Equal("import_busy", second.Error?.Code);
        Assert.Equal((true, "first"), await first);

        // A reading that fails gives its turn back too.
        await Assert.ThrowsAsync<InvalidDataException>(() => lane.RunAsync<string>(static () => throw new InvalidDataException("x"), Token));
        Assert.Equal((true, "third"), await lane.RunAsync(static () => "third", Token));
    }

    /// <summary>
    /// Reads a file that is refused.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="format">How it is written.</param>
    /// <param name="maxRows">The most rows.</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <returns>What the person is told.</returns>
    private static async Task<string> RefusalAsync(byte[] file, TableFormat format, int maxRows = 10, int maxColumns = 10)
    {
        using var lane = new SpreadsheetLane();
        using var content = new MemoryStream(file);
        var result = await new LocalTableReader(lane).ReadAsync(content, file.Length, format, maxRows, maxColumns, Token);
        Assert.NotNull(result.Error);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        return result.Error.Message;
    }
}
