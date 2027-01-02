using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Options;
using ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentCapture;
using ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentChecks;
using ODC.Modules.Documents.Documents.Capture.Queries.ReadIncomingFile;
using ODC.Modules.Documents.Documents.Capture.Queries.ReadNewFile;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The proposals read in a file through the pipeline: who gets them, what they hold back, and that nothing of the file is
/// left behind.
/// </summary>
public sealed class CaptureTests : DocumentCardTestBase, IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The first bytes of a picture.
    /// </summary>
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];

    /// <summary>
    /// The settings.
    /// </summary>
    private readonly CaptureOptions _options = new();

    /// <summary>
    /// The settings of the recognition.
    /// </summary>
    private readonly CaptureScanOptions _scans = new();

    /// <summary>
    /// The service that recognizes scans.
    /// </summary>
    private readonly Recognizer _recognizer = new();

    /// <summary>
    /// What was logged.
    /// </summary>
    private readonly LogLines _log = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="CaptureTests"/> class.
    /// </summary>
    /// <param name="database">The PostgreSQL test database of the class.</param>
    public CaptureTests(PostgresDatabase database)
        : base(database)
        => World.Configure = services =>
        {
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(_log));
            services.AddMetrics();
            services.TryAddSingleton<OdcMetrics>();
            services.AddSingleton(Options.Create(_options));
            services.AddSingleton(Options.Create(_scans));
            services.AddSingleton<ITextRecognizer>(_recognizer);
        };

    [Fact]
    public async Task A_new_file_is_read_and_nothing_of_it_is_left()
    {
        var supplier = await AddSupplierAsync();
        World.World.A.SetEdrpou(CaptureSamples.Customer);
        await World.Db.SaveChangesAsync(Token);
        var audited = World.Audit.Entries.Count;

        var read = (await Member(World.AuthorA).SendAsync(new ReadNewFileQuery(Upload("act.txt", CaptureSamples.Act), Recognize: false))).Ok();

        Assert.Equal((CaptureSource.FileText, CaptureState.Read, false), (read.Source, read.State, read.IsTruncated));
        Assert.Equal((BuiltInDocumentTypes.Act, "Акт"), Assert.Single(read.Types.Select(static t => (t.TypeId, t.Name))));
        Assert.Equal("15", Value(read, CapturedField.Number).Value);
        Assert.Equal(("2026-10-19", "19.10.2026"), (Value(read, CapturedField.Date).Value, Value(read, CapturedField.Date).Display));
        Assert.Equal((supplier, CaptureLevel.Reliable), (Value(read, CapturedField.Counterparty).CounterpartyId!.Value, Value(read, CapturedField.Counterparty).Level));
        Assert.Equal("1200.00", Value(read, CapturedField.Amount).Value);
        Assert.Equal("UA223052990000026001234567890", Value(read, CapturedField.Iban).Value);
        Assert.DoesNotContain(read.Values, static v => v.Field == CapturedField.CounterpartyCode);
        Assert.All(read.Values, static v => Assert.InRange(v.Snippet.Length, 1, Snippets.MaxLength));

        Assert.Empty(World.Files.Stored);
        Assert.Equal(audited, World.Audit.Entries.Count);
        Assert.False(await Dated.Documents.AnyAsync(Token));
        Assert.DoesNotContain(_log.Lines, static l => l.Contains("Промінь", StringComparison.OrdinalIgnoreCase) || l.Contains(CaptureSamples.Supplier, StringComparison.Ordinal) || l.Contains("act.txt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_received_file_is_read_by_whoever_registers_and_never_dated_tomorrow()
    {
        Assert.Equal(ErrorType.Forbidden, (await Member(World.AuthorA).SendAsync(new ReadIncomingFileQuery(Upload("a.txt", CaptureSamples.Act), false))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new ReadNewFileQuery(Upload("a.txt", CaptureSamples.Act), false))).Failure());

        World.Clock.Now = new DateTimeOffset(2026, 10, 18, 10, 0, 0, TimeSpan.Zero);
        var early = (await Member(World.RegistrarA).SendAsync(new ReadIncomingFileQuery(Upload("a.txt", CaptureSamples.Act), false))).Ok();
        Assert.DoesNotContain(early.Values, static v => v.Field == CapturedField.Date);

        // The nineteenth began in Kyiv, not yet in Greenwich.
        World.Clock.Now = new DateTimeOffset(2026, 10, 18, 22, 0, 0, TimeSpan.Zero);
        var today = (await Member(World.RegistrarA).SendAsync(new ReadIncomingFileQuery(Upload("a.txt", CaptureSamples.Act), false))).Ok();
        Assert.Equal("2026-10-19", Value(today, CapturedField.Date).Value);
    }

    [Fact]
    public async Task A_taxpayer_number_is_shown_whole_only_to_whoever_keeps_the_directory()
    {
        const string text = "Акт № 3\nВиконавець: ФОП Бойко Іван, РНОКПП 1234567899";

        var hidden = (await Member(World.AuthorA).SendAsync(new ReadNewFileQuery(Upload("a.txt", text), false))).Ok();
        Assert.Equal("******7899", Value(hidden, CapturedField.CounterpartyCode).Value);
        Assert.DoesNotContain("1234567899", JsonSerializer.Serialize(hidden), StringComparison.Ordinal);

        var whole = (await Member(World.RegistrarA).SendAsync(new ReadNewFileQuery(Upload("a.txt", text), false))).Ok();
        Assert.Equal("1234567899", Value(whole, CapturedField.CounterpartyCode).Value);
    }

    [Fact]
    public async Task A_similar_name_of_the_directory_is_to_be_checked()
    {
        var supplier = await AddSupplierAsync();

        var read = (await Member(World.AuthorA).SendAsync(new ReadNewFileQuery(Upload("a.txt", "Акт № 3\nВиконавець: ТОВ «Промінь»"), false))).Ok();

        var party = Value(read, CapturedField.Counterparty);
        Assert.Equal((supplier, CaptureLevel.Check), (party.CounterpartyId!.Value, party.Level));
        Assert.Contains(CaptureReason.SimilarName, party.Reasons);
    }

    [Fact]
    public async Task The_file_of_a_document_is_read_for_its_author_and_its_registrar_alone()
    {
        var id = await SaveAsync(submit: true);

        Assert.Equal("15", Value((await Member(World.AuthorA).SendAsync(new GetDocumentCaptureQuery(id, false))).Ok(), CapturedField.Number).Value);
        Assert.True((await Member(World.RegistrarA).SendAsync(new GetDocumentCaptureQuery(id, false))).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerA).SendAsync(new GetDocumentCaptureQuery(id, false))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerA).SendAsync(new GetDocumentChecksQuery(id))).Failure());
        Assert.False((await Member(World.OutsiderA).SendAsync(new GetDocumentCaptureQuery(id, false))).IsSuccess);
        Assert.False((await Guest(World.SignerB).SendAsync(new GetDocumentCaptureQuery(id, false))).IsSuccess);
        Assert.False((await Guest(World.SignerB).SendAsync(new GetDocumentChecksQuery(id))).IsSuccess);
    }

    [Fact]
    public async Task The_requisites_of_a_document_are_looked_for_in_its_text()
    {
        var checks = (await Member(World.AuthorA).SendAsync(new GetDocumentChecksQuery(await SaveAsync(submit: false)))).Ok();

        Assert.Equal(CaptureState.Read, checks.State);
        Assert.Equal(RequisiteLists.Of("Act"), checks.Requisites.Select(static r => r.Requisite));
        Assert.DoesNotContain(checks.Requisites, static r => r.Outcome == RequisiteOutcome.NotFoundInText);
        Assert.Empty(checks.Contracts);
        Assert.Empty(checks.Duplicates);
    }

    [Fact]
    public async Task A_cabinet_that_reads_no_files_answers_so()
    {
        _options.Enabled = false;

        var refused = await Member(World.AuthorA).SendAsync(new ReadNewFileQuery(Upload("a.txt", CaptureSamples.Act), false));

        Assert.Equal((ErrorType.NotFound, CaptureErrors.OffCode), (refused.Error!.Type, refused.Error.Code));
    }

    [Fact]
    public async Task A_scan_is_recognized_only_when_asked_for_and_never_reliable()
    {
        Assert.Equal(CaptureState.NoText, (await ScanAsync(recognize: true)).Ok().State);
        _scans.Enabled = true;
        Assert.Equal(CaptureState.NeedsRecognition, (await ScanAsync(recognize: false)).Ok().State);
        Assert.Equal(0, _recognizer.Asked);

        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, CaptureSamples.Act);
        var read = (await ScanAsync(recognize: true)).Ok();
        Assert.Equal((CaptureSource.Recognized, CaptureState.Read), (read.Source, read.State));
        Assert.NotEmpty(read.Values);
        Assert.All(read.Values, static v => Assert.True(v.Level >= CaptureLevel.Check && v.Reasons.Contains(CaptureReason.Recognized)));

        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Busy);
        Assert.Equal(CaptureLane.CaptureBusyCode, (await ScanAsync(recognize: true)).Error!.Code);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Unavailable);
        Assert.Equal(ProcessingErrors.UnavailableCode, (await ScanAsync(recognize: true)).Error!.Code);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Refused);
        Assert.Equal(CaptureState.Failed, (await ScanAsync(recognize: true)).Ok().State);
    }

    [Fact]
    public void One_person_has_one_file_read_at_a_time()
    {
        using var lane = new CaptureLane(1, TimeSpan.Zero);
        var first = lane.Begin(World.AuthorA.Id);

        Assert.NotNull(first);
        Assert.Null(lane.Begin(World.AuthorA.Id));
        using var other = lane.Begin(World.SignerA.Id);
        Assert.NotNull(other);
        first.Dispose();
        using var again = lane.Begin(World.AuthorA.Id);
        Assert.NotNull(again);
    }

    [Fact]
    public async Task A_text_made_to_keep_the_rules_busy_ends_in_time()
    {
        var hostile = string.Concat(Enumerable.Repeat("РАХУНОК ВСЬОГО № 1 000 000 000 UA0 1 2 3 4 ТОВ « ВІД 1.1. ОДНА ТИСЯЧА ПДВ ", 8_000));
        var watch = Stopwatch.StartNew();

        var read = (await Member(World.AuthorA).SendAsync(new ReadNewFileQuery(Upload("a.txt", hostile), false))).Ok();

        Assert.True(read.State is CaptureState.Read or CaptureState.Failed);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(20));
    }

    [Theory]
    [InlineData(false, null, true)]
    [InlineData(true, null, false)]
    [InlineData(true, "https://processing:8443", true)]
    public void Scans_need_the_processing_service(bool enabled, string? url, bool succeeds)
    {
        var result = new CaptureSettings(Options.Create(new ProcessingOptions { Url = url ?? string.Empty })).Validate(null, new CaptureScanOptions { Enabled = enabled });

        Assert.Equal(succeeds, result.Succeeded);
    }

    /// <summary>
    /// The first value of a field.
    /// </summary>
    /// <param name="read">The answer.</param>
    /// <param name="field">The field.</param>
    /// <returns>The value.</returns>
    private static CapturedValueDto Value(CaptureDto read, CapturedField field) => read.Values.First(v => v.Field == field);

    /// <summary>
    /// Reads a picture.
    /// </summary>
    /// <param name="recognize">Whether its words are to be recognized.</param>
    /// <returns>The answer.</returns>
    private Task<Result<CaptureDto>> ScanAsync(bool recognize)
        => Member(World.AuthorA).SendAsync(new ReadNewFileQuery(new FileUpload(new MemoryStream(Png), "scan.png", "image/png", Png.Length), recognize));

    /// <summary>
    /// Adds the supplier of the act to the directory.
    /// </summary>
    /// <returns>Its record.</returns>
    private async Task<Guid> AddSupplierAsync()
        => (await Member(World.RegistrarA).SendAsync(new CreateCounterpartyCommand(new CounterpartyData(CounterpartyKind.LegalEntity, "ТОВ «Промінь»", null, CaptureSamples.Supplier, null, null, [])))).Ok();

    /// <summary>
    /// Saves the act as a document.
    /// </summary>
    /// <param name="submit">Whether it is sent.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> SaveAsync(bool submit)
        => (await Member(World.AuthorA).SendAsync(new CreateDocumentCommand(
            "Акт", null, BuiltInDocumentTypes.Act, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, submit, Upload("act.txt", CaptureSamples.Act)))).Ok();

    /// <summary>
    /// The service that recognizes scans.
    /// </summary>
    private sealed class Recognizer : ITextRecognizer
    {
        /// <summary>
        /// Gets or sets the answer.
        /// </summary>
        public Func<RecognitionAnswer> Answer { get; set; } = static () => new RecognitionAnswer(RecognitionVerdict.Unavailable);

        /// <summary>
        /// Gets how many scans were sent.
        /// </summary>
        public int Asked { get; private set; }

        /// <inheritdoc />
        public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(true);

        /// <inheritdoc />
        public Task<RecognitionAnswer> RecognizeAsync(Stream content, long length, int firstPage, int maxPages, CancellationToken cancellationToken)
            => throw new InvalidOperationException("The card asks for the lines.");

        /// <inheritdoc />
        public Task<RecognitionAnswer> RecognizeLinesAsync(Stream content, long length, int maxPages, TimeSpan timeLimit, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(Answer());
        }
    }

    /// <summary>
    /// Keeps every line of the log.
    /// </summary>
    private sealed class LogLines : ILoggerProvider, ILogger
    {
        /// <summary>
        /// Gets the lines.
        /// </summary>
        public ConcurrentQueue<string> Lines { get; } = new();

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => this;

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            Lines.Enqueue($"{formatter(state, exception)} {exception}");
        }

        /// <inheritdoc />
        public void Dispose()
        {
            // Nothing to let go of.
        }
    }
}
