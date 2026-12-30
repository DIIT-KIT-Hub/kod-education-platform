using System.Net;
using ClosedXML.Excel;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Workbooks;
using ODC.Processing.Tests.Support;

namespace ODC.Processing.Tests.Workbooks;

/// <summary>
/// Uploaded tables read over a real connection: the rows the library reads (its own tests are the cabinet's,
/// <c>TableReaderTests</c>), and nothing of a refused file but the reason and the cell.
/// </summary>
public sealed class WorkbooksEndpointTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_rows_of_a_table_come_back_as_the_library_reads_them()
    {
        var workbook = Workbook(static sheet =>
        {
            sheet.Cell(3, 1).Value = "Email";
            sheet.Cell(3, 2).Value = "Дата";
            sheet.Cell(4, 1).Value = "a@example.com";
            sheet.Cell(4, 2).Value = new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Unspecified);
        });
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed("odc-worker");

        foreach (var (kind, file) in new[] { (TableKind.Xlsx, workbook), (TableKind.Csv, [.. "Email;Ім'я\r\na@example.com;\"О; Олег\"\r\n"u8]) })
        {
            using var response = await SendAsync(client, new ByteArrayContent(file), TableRequest.NameOf(kind));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(TableFrame.ContentType, response.Content.Headers.ContentType?.MediaType);
            var table = TableFrame.Read(await response.Content.ReadAsByteArrayAsync(Token), 20, 10);
            using var content = new MemoryStream(file);
            var expected = TableReader.Read(content, kind, 20, 10).Table;
            Assert.NotNull(table);
            Assert.NotNull(expected);
            Assert.Equal(expected.FirstRow, table.FirstRow);
            Assert.Equal(expected.Rows, table.Rows);
        }
    }

    [Fact]
    public async Task A_file_that_is_refused_is_named_by_the_reason_and_the_cell_alone()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed("odc-worker");

        await AssertRefusedAsync(client, Workbook(static sheet => sheet.Cell("B7").FormulaA1 = "1+1"), ProcessingOutcomes.Formula, "B7");
        await AssertRefusedAsync(client, Workbook(static sheet => sheet.Cell(1, 11).Value = "x"), ProcessingOutcomes.TableTooWide);
        var hiddenRow = Workbook(static sheet =>
        {
            sheet.Cell(2, 1).Value = "x";
            sheet.Row(2).Hide();
        });
        await AssertRefusedAsync(client, hiddenRow, ProcessingOutcomes.HiddenCells);
        var hiddenSheet = Workbook(static sheet =>
        {
            sheet.Cell(1, 1).Value = "x";
            sheet.Workbook.Worksheets.Add("Видимий");
            sheet.Hide();
        });
        await AssertRefusedAsync(client, hiddenSheet, ProcessingOutcomes.HiddenSheet);
        await AssertRefusedAsync(client, RunningService.Fixture("plain.png"), ProcessingOutcomes.NotATable);
        using var csv = await SendAsync(client, new ByteArrayContent([.. Enumerable.Repeat("a\n"u8.ToArray(), 21).SelectMany(static line => line)]), "csv");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, ProcessingOutcomes.TooManyRows), (csv.StatusCode, RunningService.OutcomeOf(csv)));

        // A refusal takes no place: the next table is read.
        using var next = await SendAsync(client, new ByteArrayContent("a"u8.ToArray()), "csv");
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
    }

    [Fact]
    public async Task Only_a_client_named_for_tables_may_send_them()
    {
        await using var service = await RunningService.StartAsync(static _ => ["--Workbooks:AllowedClients:0=odc-worker"]);
        using var web = service.Allowed();
        using var worker = service.Allowed("odc-worker");

        using var refused = await SendAsync(web, new ByteArrayContent("a"u8.ToArray()), "csv");
        using var taken = await SendAsync(worker, new ByteArrayContent("a"u8.ToArray()), "csv");

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.OK, taken.StatusCode);

        // Whoever may not send tables still sends images.
        using var image = await RunningService.SendImageAsync(web, new ByteArrayContent(RunningService.Fixture("plain.png")));
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
    }

    [Theory]
    [InlineData(null, "20,10")]
    [InlineData("ods", "20,10")]
    [InlineData("csv", null)]
    [InlineData("csv", "20")]
    [InlineData("csv", "0,10")]
    [InlineData("csv", "10002,10")]
    public async Task A_request_that_does_not_say_what_it_sends_is_refused_before_it_is_read(string? kind, string? size)
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed("odc-worker");

        using var response = await SendAsync(client, new ByteArrayContent("a"u8.ToArray()), kind, size);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_table_beyond_the_limit_is_refused_by_its_length()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed("odc-worker");

        using var response = await SendAsync(client, new ByteArrayContent(new byte[ProcessingLimits.MaxTableBytes + 1]), "csv");

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    /// <summary>
    /// Asserts that a workbook is refused for good.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="file">The file.</param>
    /// <param name="outcome">The reason.</param>
    /// <param name="cell">The cell, if one is named.</param>
    /// <returns>A task.</returns>
    private static async Task AssertRefusedAsync(HttpClient client, byte[] file, string outcome, string? cell = null)
    {
        using var response = await SendAsync(client, new ByteArrayContent(file), "xlsx");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(outcome, RunningService.OutcomeOf(response));
        Assert.Equal(cell, response.Headers.TryGetValues(ProcessingHeaders.Cell, out var cells) ? cells.Single() : null);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
    }

    /// <summary>
    /// Sends a table.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="content">The file.</param>
    /// <param name="kind">How the request says it is written.</param>
    /// <param name="size">The most rows and columns the request asks for.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpContent content, string? kind, string? size = "20,10")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ProcessingRoutes.Workbooks)
        {
            Content = content,
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        if (kind is not null)
        {
            request.Headers.Add(ProcessingHeaders.TableKind, kind);
        }

        if (size is not null)
        {
            request.Headers.Add(ProcessingHeaders.TableSize, size);
        }

        return await client.SendAsync(request, Token);
    }

    /// <summary>
    /// Writes a workbook of one sheet.
    /// </summary>
    /// <param name="fill">Fills the sheet.</param>
    /// <returns>The file.</returns>
    private static byte[] Workbook(Action<IXLWorksheet> fill)
    {
        using var workbook = new XLWorkbook();
        fill(workbook.Worksheets.Add("Дані"));
        using var file = new MemoryStream();
        workbook.SaveAs(file);
        return file.ToArray();
    }
}
