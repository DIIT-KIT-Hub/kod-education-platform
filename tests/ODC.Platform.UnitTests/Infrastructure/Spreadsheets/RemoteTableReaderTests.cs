using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.Platform.Shared.Files;
using ODC.Platform.UnitTests.Infrastructure.Processing;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Workbooks;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Spreadsheets;

/// <summary>
/// Uploaded tables read by the processing service: what the cabinet makes of its answers, whatever they are, and of a
/// service that goes down.
/// </summary>
public sealed class RemoteTableReaderTests
{
    /// <summary>
    /// Gets files nobody should have to open and one that is right, by what is wrong with them.
    /// </summary>
    public static TheoryData<string> Files => ["right", "formula", "hidden sheet", "hidden row", "far away", "shared text", "no workbook"];

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_request_names_the_kind_the_size_and_the_length_and_the_rows_are_taken()
    {
        HttpRequestMessage? sent = null;
        byte[] body = [];
        var file = "Email;Ім'я\na@example.com;Олег\n"u8.ToArray();

        var result = await ReadAsync(
            file,
            async (request, token) =>
            {
                sent = request;
                body = await request.Content!.ReadAsByteArrayAsync(token);
                return await ServeAsync(request, token);
            },
            TableFormat.Csv);

        Assert.Equal([["Email", "Ім'я"], ["a@example.com", "Олег"]], result.Ok().Rows);
        Assert.Equal(file, body);
        Assert.NotNull(sent);
        Assert.Equal(new Uri("https://processing.test:8443/v1/workbooks"), sent.RequestUri);
        Assert.Equal("csv", Assert.Single(sent.Headers.GetValues(ProcessingHeaders.TableKind)));
        Assert.Equal("20,10", Assert.Single(sent.Headers.GetValues(ProcessingHeaders.TableSize)));
        Assert.Equal(file.Length, sent.Content!.Headers.ContentLength);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public async Task The_service_and_the_cabinets_own_reader_come_to_the_same(string name)
    {
        var file = FileOf(name);
        using var lane = new SpreadsheetLane();
        using var content = new MemoryStream(file);
        var here = await new LocalTableReader(lane).ReadAsync(content, file.Length, TableFormat.Xlsx, 20, 10, Token);
        var there = await ReadAsync(file, ServeAsync);

        Assert.Equal((here.IsSuccess, here.Error?.Code, here.Error?.Message), (there.IsSuccess, there.Error?.Code, there.Error?.Message));
        Assert.Equal(name == "right", there.IsSuccess);
        if (there.IsSuccess)
        {
            Assert.Equal(here.Ok().FirstRow, there.Ok().FirstRow);
            Assert.Equal(here.Ok().Rows, there.Ok().Rows);
        }
    }

    [Fact]
    public async Task An_answer_that_is_not_rows_within_the_limits_is_never_used()
    {
        var tooMany = new TableRows(1, [.. Enumerable.Repeat<IReadOnlyList<string>>(["a"], 21)]);
        byte[][] answers =
        [
            [.. "<html><script>alert(1)</script></html>"u8],
            [],
            TableFrame.Write(tooMany),
            TableFrame.Write(new TableRows(0, [["a"]])),
            TableFrame.Write(new TableRows(1, [["a\0"]])),
        ];
        foreach (var answer in answers)
        {
            Assert.Equal((ProcessingErrors.UnavailableCode, ErrorType.Unavailable), Refusal(await ReadAsync(FileOf("right"), (_, _) => Task.FromResult(Answer(answer)))));
        }
    }

    [Fact]
    public async Task What_a_refusal_names_is_shown_only_when_it_is_the_address_of_a_cell()
    {
        var result = await ReadAsync(FileOf("right"), static (_, _) => Task.FromResult(Refuse(HttpStatusCode.UnprocessableEntity, ProcessingOutcomes.Formula, "call 0800-000-000")));

        Assert.Equal("Не вдалося прочитати файл XLSX. Переконайтеся, що це коректна книга Excel.", result.Error?.Message);
        Assert.Equal(ErrorType.Validation, result.Failure());
    }

    [Fact]
    public async Task A_service_that_is_busy_or_not_there_is_no_fault_of_the_file()
    {
        var time = new HurriedTime();
        Assert.Equal(("import_busy", ErrorType.Unavailable), Refusal(await ReadAsync(FileOf("right"), static (_, _) => Task.FromResult(Refuse(HttpStatusCode.ServiceUnavailable, ProcessingOutcomes.Busy)), time: time)));
        Assert.Equal((ProcessingErrors.UnavailableCode, ErrorType.Unavailable), Refusal(await ReadAsync(FileOf("right"), static (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)), time: time)));

        // Never reached: the file did not leave the cabinet.
        var away = new Away();
        var client = new ProcessingClient(away, Options.Create(new ProcessingOptions { Url = "https://processing.test:8443" }), NullLogger<ProcessingClient>.Instance);
        using var content = new MemoryStream(FileOf("right"));
        var result = await new RemoteTableReader(client, time, NullLogger<RemoteTableReader>.Instance).ReadAsync(content, content.Length, TableFormat.Xlsx, 20, 10, Token);

        Assert.Equal((ProcessingErrors.UnavailableCode, ErrorType.Unavailable), Refusal(result));
        Assert.Equal((1, 0), (away.Requests, time.Pauses));
    }

    [Fact]
    public async Task A_file_that_takes_the_service_down_twice_is_refused_for_good()
    {
        // Correction of ADR 0012: tried again for ever, such a file took the service down at every run of its import.
        var requests = 0;
        var result = await ReadAsync(
            FileOf("right"),
            (_, _) => ++requests == 2 ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)) : throw new HttpRequestException("The connection was reset."));

        Assert.Equal((TableErrors.TooComplexCode, ErrorType.Validation), Refusal(result));

        // Broke off, was starting anew, broke off again.
        Assert.Equal(3, requests);
    }

    [Fact]
    public async Task A_service_that_went_down_once_is_asked_again_with_the_whole_file()
    {
        var requests = 0;
        var time = new HurriedTime();
        var result = await ReadAsync(
            FileOf("right"),
            (request, token) => ++requests switch
            {
                1 => throw new HttpRequestException("The connection was reset."),
                2 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)),
                3 => Task.FromResult(Refuse(HttpStatusCode.ServiceUnavailable, ProcessingOutcomes.Busy)),
                _ => ServeAsync(request, token),
            },
            time: time);

        Assert.Equal([["Email", "Ім'я"], ["a@example.com", "Олег"]], result.Ok().Rows);
        Assert.Equal((4, 3), (requests, time.Pauses));
    }

    [Fact]
    public async Task A_service_that_does_not_come_back_leaves_the_file_for_later()
    {
        var requests = 0;
        var result = await ReadAsync(
            FileOf("right"),
            (_, _) => ++requests == 1 ? throw new HttpRequestException("The connection was reset.") : Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)));

        Assert.Equal((ProcessingErrors.UnavailableCode, ErrorType.Unavailable), Refusal(result));
        Assert.Equal(9, requests);
    }

    [Fact]
    public async Task A_file_of_no_length_or_beyond_the_limit_is_not_sent()
    {
        foreach (var length in new[] { 0, ProcessingLimits.MaxTableBytes + 1 })
        {
            var client = ProcessingFixture.Client(static (_, _) => throw new InvalidOperationException("Nothing should have been sent."));
            var result = await new RemoteTableReader(client, TimeProvider.System, NullLogger<RemoteTableReader>.Instance).ReadAsync(Stream.Null, length, TableFormat.Xlsx, 20, 10, Token);
            Assert.Equal(ErrorType.Validation, result.Failure());
        }
    }

    /// <summary>
    /// Makes a file.
    /// </summary>
    /// <param name="name">What is wrong with it.</param>
    /// <returns>The file.</returns>
    private static byte[] FileOf(string name) => name switch
    {
        "right" => RawWorkbook.Of($"<sheetData>{RawWorkbook.Row(3, "Email", "Ім'я")}{RawWorkbook.Row(4, "a@example.com", "Олег")}</sheetData>"),
        "formula" => RawWorkbook.Of("<sheetData><row r=\"1\"><c r=\"A1\"><f>SUMPRODUCT(B1:XFD1048576)</f></c></row></sheetData>"),
        "hidden sheet" => RawWorkbook.Of($"<sheetData>{RawWorkbook.Row(1, "a")}</sheetData>", state: "veryHidden"),
        "hidden row" => RawWorkbook.Of($"<sheetData>{RawWorkbook.RowWith(1, "hidden=\"1\"", "a")}</sheetData>"),
        "far away" => RawWorkbook.Of("<sheetData><row r=\"1\"><c r=\"XFD1\" t=\"str\"><v>x</v></c></row></sheetData>"),
        "shared text" => RawWorkbook.Of($"<sheetData>{RawWorkbook.Row(1, "a")}</sheetData>", new string('a', 8_000_001)),
        _ => [.. "not a workbook"u8],
    };

    /// <summary>
    /// Answers as the service does.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> ServeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Assert.True(TableRequest.TryParse(request.Headers.GetValues(ProcessingHeaders.TableSize).Single(), out var maxRows, out var maxColumns));
        using var content = new MemoryStream(await request.Content!.ReadAsByteArrayAsync(cancellationToken));
        var outcome = TableReader.Read(content, TableRequest.KindOf(request.Headers.GetValues(ProcessingHeaders.TableKind).Single())!.Value, maxRows, maxColumns);
        return outcome.Table is { } table ? Answer(TableFrame.Write(table)) : Refuse(HttpStatusCode.UnprocessableEntity, TableRequest.NameOf(outcome.Verdict), outcome.Cell);
    }

    /// <summary>
    /// An answer with a content.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Answer(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    /// <summary>
    /// A refusal.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="outcome">The reason.</param>
    /// <param name="cell">The cell it names, if any.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Refuse(HttpStatusCode status, string outcome, string? cell = null)
    {
        var response = new HttpResponseMessage(status);
        response.Headers.Add(ProcessingHeaders.Outcome, outcome);
        if (cell is not null)
        {
            response.Headers.TryAddWithoutValidation(ProcessingHeaders.Cell, cell);
        }

        return response;
    }

    /// <summary>
    /// The code and the kind of a refusal.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The code and the kind.</returns>
    private static (string Code, ErrorType Type) Refusal(Result<UploadedTable> result)
    {
        Assert.NotNull(result.Error);
        return (result.Error.Code, result.Error.Type);
    }

    /// <summary>
    /// Has a service read a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="service">The service.</param>
    /// <param name="format">How the file is written.</param>
    /// <param name="time">The clock of the pauses (one that lets none pass, by default).</param>
    /// <returns>The rows or the refusal.</returns>
    private static async Task<Result<UploadedTable>> ReadAsync(byte[] file, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> service, TableFormat format = TableFormat.Xlsx, TimeProvider? time = null)
    {
        using var content = new MemoryStream(file);
        var result = await new RemoteTableReader(ProcessingFixture.Client(service), time ?? new HurriedTime(), NullLogger<RemoteTableReader>.Instance).ReadAsync(content, file.Length, format, 20, 10, Token);
        Assert.True(content.CanRead);
        return result;
    }

    /// <summary>
    /// A clock whose pauses end at once.
    /// </summary>
    private sealed class HurriedTime : TimeProvider
    {
        /// <summary>
        /// Gets how many pauses were made.
        /// </summary>
        public int Pauses { get; private set; }

        /// <inheritdoc />
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Pauses++;
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    /// <summary>
    /// A service nobody listens at: the connection fails before anything of the file is read.
    /// </summary>
    private sealed class Away : HttpMessageHandler, IHttpClientFactory
    {
        /// <summary>
        /// Gets how many times it was called.
        /// </summary>
        public int Requests { get; private set; }

        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            throw new HttpRequestException("Connection refused.", new SocketException((int)SocketError.ConnectionRefused));
        }
    }
}
