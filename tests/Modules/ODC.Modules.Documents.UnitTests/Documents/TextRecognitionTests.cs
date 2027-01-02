using System.Diagnostics.Metrics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Search.Commands.RebuildSearchIndex;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Modules.Documents.Documents.Search.Persistence;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The words of scans: which files are scans, what becomes of each answer, and that a service that is away or a file nobody
/// can read is not asked about for ever.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class TextRecognitionTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The service.
    /// </summary>
    private readonly Recognizer _recognizer = new();

    /// <summary>
    /// The storage the scans are opened from (the world's by default).
    /// </summary>
    private IFileStorage? _files;

    /// <summary>
    /// The most pages read of one scan.
    /// </summary>
    private int _maxPages = 300;

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_words_of_a_scan_are_found_and_the_piece_says_they_were_recognized()
    {
        var id = await AddAsync("scan.png");
        _ = await AddAsync("text.txt");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "Наказ про відпустку", IsTruncated: true);

        Assert.True(await RecognizeAsync());
        Assert.False(await RecognizeAsync());

        Assert.Equal(1, _recognizer.Asked);
        var found = Assert.Single(await FindAsync("відпустку"));
        Assert.Equal(id, found.Id);
        Assert.True(found.Snippet?.IsRecognized);
        var text = await TextOfAsync(id);
        Assert.Equal((DocumentTextState.Indexed, DocumentTextSource.Recognized, true, null), (text.State, text.Source, text.IsTruncated, text.RecognizeAt));
        Assert.Equal(World.Clock.Now, text.RecognizedAt);

        // Read again, the file has no text of its own: the words stay found until the scan is read anew.
        Assert.True((await World.As(World.RegistrarA).SendAsync(new RebuildSearchIndexCommand())).IsSuccess);
        _ = await SearchIndex.RunAsync(World);
        Assert.Single(await FindAsync("відпустку"));
        Assert.NotNull((await TextOfAsync(id)).RecognizeAt);
    }

    [Fact]
    public async Task A_long_scan_is_read_in_parts_and_a_scan_not_begun_goes_before_its_next_part()
    {
        var thesis = await AddAsync("thesis.png");
        var order = await AddAsync("order.png");
        _ = await SearchIndex.RunAsync(World);

        // One scan has a single page; the other 130, the first fifty of them a cover and blank sheets.
        _recognizer.Answer = () => (_recognizer.Files[^1], _recognizer.Parts[^1].First) switch
        {
            ("order.png", _) => new RecognitionAnswer(RecognitionVerdict.Recognized, "наказ"),
            (_, 1) => new RecognitionAnswer(RecognitionVerdict.Recognized, string.Empty, NextPage: 51),
            (_, 51) => new RecognitionAnswer(RecognitionVerdict.Recognized, "вступ до дипломної", IsTruncated: true, NextPage: 101),
            _ => new RecognitionAnswer(RecognitionVerdict.Recognized, "висновки роботи"),
        };

        Assert.Equal(4, await RecognizeAllAsync());

        // Both are begun before the long one goes on, each part asked for the pages left of the three hundred.
        Assert.Equal(["order.png", "thesis.png"], _recognizer.Files.Take(2).Order());
        Assert.Equal([(1, 300), (1, 300), (51, 250), (101, 200)], _recognizer.Parts);
        var text = await TextOfAsync(thesis);
        Assert.Equal("вступ до дипломної висновки роботи", text.Text);

        // A page of the second part could not be read: the whole text says so, though the last part read all of its own.
        Assert.Equal((DocumentTextState.Indexed, DocumentTextSource.Recognized, true, null, 100), (text.State, text.Source, text.IsTruncated, text.RecognizeAt, text.RecognizedPages));
        Assert.Equal(thesis, Assert.Single(await FindAsync("вступ висновки")).Id);
        Assert.False((await TextOfAsync(order)).IsTruncated);
    }

    [Fact]
    public async Task A_scan_is_read_to_the_pages_of_one_scan_and_keeps_its_first_parts_when_a_later_one_is_refused()
    {
        var limited = await AddAsync("limited.png");
        _ = await SearchIndex.RunAsync(World);
        _maxPages = 80;
        _recognizer.Answer = () => _recognizer.Parts[^1].First == 1
            ? new RecognitionAnswer(RecognitionVerdict.Recognized, "початок", NextPage: 51)
            : new RecognitionAnswer(RecognitionVerdict.Recognized, "середина", NextPage: 81);

        Assert.Equal(2, await RecognizeAllAsync());

        // The second part was asked only for the pages left of the eighty, and what follows them was left out.
        Assert.Equal((51, 30), _recognizer.Parts[^1]);
        var text = await TextOfAsync(limited);
        Assert.Equal(("початок середина", true, null), (text.Text, text.IsTruncated, text.RecognizeAt));

        var refused = await AddAsync("refused.png");
        _ = await SearchIndex.RunAsync(World);
        _maxPages = 300;
        _recognizer.Answer = () => _recognizer.Parts[^1].First == 1
            ? new RecognitionAnswer(RecognitionVerdict.Recognized, "читається", NextPage: 51)
            : new RecognitionAnswer(RecognitionVerdict.Refused);

        Assert.Equal(2, await RecognizeAllAsync());

        text = await TextOfAsync(refused);
        Assert.Equal((DocumentTextState.Indexed, "читається", true, null, null), (text.State, text.Text, text.IsTruncated, text.FailureCode, text.RecognizeAt));

        // A service that names no later page than the one it was asked for is not asked for ever.
        var stuck = await AddAsync("stuck.png");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "слово", NextPage: 1);

        Assert.Equal(1, await RecognizeAllAsync());
        Assert.Equal(("слово", true), ((await TextOfAsync(stuck)).Text, (await TextOfAsync(stuck)).IsTruncated));
    }

    [Fact]
    public async Task A_long_scan_is_one_file_of_the_day_and_is_read_to_its_end_when_the_day_is_used_up()
    {
        var thesis = await AddAsync("thesis.png");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = () => _recognizer.Parts[^1].First switch
        {
            1 => new RecognitionAnswer(RecognitionVerdict.Recognized, "перша", NextPage: 51),
            51 => new RecognitionAnswer(RecognitionVerdict.Recognized, "друга", NextPage: 101),
            _ => new RecognitionAnswer(RecognitionVerdict.Recognized, "третя"),
        };

        // The first part uses up the one file of the day; the others are parts of that very file.
        Assert.Equal(3, await RecognizeAllAsync(filesPerDay: 1));
        Assert.Equal(("перша друга третя", false), ((await TextOfAsync(thesis)).Text, (await TextOfAsync(thesis)).IsTruncated));

        // Another scan is another file: it waits for the next day.
        var order = await AddAsync("order.png");
        _ = await SearchIndex.RunAsync(World);

        Assert.Equal(0, await RecognizeAllAsync(filesPerDay: 1));
        Assert.NotNull((await TextOfAsync(order)).RecognizeAt);

        World.Clock.Now += TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "наказ");
        Assert.Equal(1, await RecognizeAllAsync(filesPerDay: 1));
    }

    [Fact]
    public async Task The_parts_of_a_scan_fill_no_more_than_the_search_keeps_of_a_file()
    {
        var id = await AddAsync("huge.png");
        _ = await SearchIndex.RunAsync(World);
        var page = string.Join(' ', Enumerable.Range(0, 50_000).Select(static i => $"слово{i % 500}"));
        _recognizer.Answer = () => new RecognitionAnswer(RecognitionVerdict.Recognized, page, NextPage: _recognizer.Parts[^1].First + 50);

        var requests = await RecognizeAllAsync();

        var text = await TextOfAsync(id);
        Assert.InRange(requests, 2, 5);
        Assert.InRange(Encoding.UTF8.GetByteCount(text.Text!), DocumentText.MaxTextBytes - 64, DocumentText.MaxTextBytes);
        Assert.Equal((true, null), (text.IsTruncated, text.RecognizeAt));
    }

    [Fact]
    public async Task A_PDF_with_next_to_no_text_keeps_it_when_the_recognition_finds_less()
    {
        var id = await AddAsync("stamp.pdf");
        _ = await SearchIndex.RunAsync(World);
        Assert.Equal((DocumentTextState.Indexed, "Stamp"), ((await TextOfAsync(id)).State, (await TextOfAsync(id)).Text));
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "St");

        Assert.True(await RecognizeAsync());

        var text = await TextOfAsync(id);
        Assert.Equal(("Stamp", DocumentTextSource.Extracted, null), (text.Text, text.Source, text.RecognizeAt));
    }

    [Fact]
    public async Task A_refused_scan_and_one_without_words_are_not_sent_again()
    {
        var refused = await AddAsync("scan.png");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Refused);
        Assert.True(await RecognizeAsync());
        var text = await TextOfAsync(refused);
        Assert.Equal((DocumentTextState.Unsupported, TextFailureCodes.Unrecognized, null), (text.State, text.FailureCode, text.RecognizeAt));

        var empty = await AddAsync("photo.png");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized);
        Assert.True(await RecognizeAsync());
        text = await TextOfAsync(empty);
        Assert.Equal((DocumentTextState.NoText, null, null), (text.State, text.FailureCode, text.RecognizeAt));

        World.Clock.Now += TimeSpan.FromDays(30);
        Assert.False(await RecognizeAsync());
        Assert.Equal(2, _recognizer.Asked);
    }

    [Fact]
    public async Task A_damaged_PDF_is_shown_to_the_recognizer_and_keeps_its_failure_unless_words_come_back()
    {
        // The recognizer's own reader mends what the cabinet's gives up.
        var mended = await AddAsync("torn-1.pdf");
        _ = await SearchIndex.RunAsync(World);
        var text = await TextOfAsync(mended);
        Assert.Equal((DocumentTextState.Failed, TextFailureCodes.Damaged), (text.State, text.FailureCode));
        Assert.NotNull(text.RecognizeAt);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "Лист про оренду");
        Assert.True(await RecognizeAsync());
        text = await TextOfAsync(mended);
        Assert.Equal((DocumentTextState.Indexed, DocumentTextSource.Recognized, null, null), (text.State, text.Source, text.FailureCode, text.RecognizeAt));
        Assert.Equal(mended, Assert.Single(await FindAsync("оренду")).Id);

        // Refused, or without a word: the file stays a damaged one.
        var refused = await AddAsync("torn-2.pdf");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Refused);
        Assert.True(await RecognizeAsync());
        text = await TextOfAsync(refused);
        Assert.Equal((DocumentTextState.Failed, TextFailureCodes.Damaged, null), (text.State, text.FailureCode, text.RecognizeAt));

        var empty = await AddAsync("torn-3.pdf");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized);
        Assert.True(await RecognizeAsync());
        text = await TextOfAsync(empty);
        Assert.Equal((DocumentTextState.Failed, TextFailureCodes.Damaged, null), (text.State, text.FailureCode, text.RecognizeAt));
    }

    [Fact]
    public async Task A_busy_service_costs_a_scan_nothing_and_one_without_an_answer_is_given_up_after_growing_pauses()
    {
        var id = await AddAsync("scan.png");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Busy);
        Assert.False(await RecognizeAsync());
        var text = await TextOfAsync(id);
        Assert.Equal((0, null, World.Clock.Now + TimeSpan.FromMinutes(5)), (text.RecognitionAttempts, text.RecognizedAt, text.RecognizeAt));

        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Unavailable);
        var pauses = new List<TimeSpan>();
        while ((await TextOfAsync(id)).RecognizeAt is { } next)
        {
            World.Clock.Now = next;
            Assert.False(await RecognizeAsync());
            if ((await TextOfAsync(id)).RecognizeAt is { } later)
            {
                pauses.Add(later - next);
            }
        }

        Assert.Equal(ScanIndexer.MaxAttempts - 1, pauses.Count);
        Assert.Equal([TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(20)], pauses.Take(3));
        Assert.Equal(TimeSpan.FromHours(12), pauses[^1]);
        Assert.Equal(TextFailureCodes.Unrecognized, (await TextOfAsync(id)).FailureCode);
    }

    [Fact]
    public async Task A_scan_replaced_before_its_file_was_opened_costs_nothing_and_the_others_go_on()
    {
        var id = await AddAsync("scan.png");
        _ = await SearchIndex.RunAsync(World);
        _files = new MeanwhileStorage(World.Files)
        {
            BeforeOpening = async () =>
            {
                // The document names another file by the time the storage is asked for the former one.
                _files = null;
                await using var db = World.OpenContext();
                var key = await db.Documents.Where(d => d.Id == id).Select(static d => d.File.StorageKey).SingleAsync(Token);
                World.Files.Stored["documents/newer"] = World.Files.Stored[key];
                _ = World.Files.Stored.Remove(key);
                _ = await db.Database.ExecuteSqlAsync($"UPDATE documents SET file_storage_key = 'documents/newer' WHERE id = {id}", Token);
            },
        };

        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "слова");
        Assert.True(await RecognizeAsync());
        Assert.Equal((0, 0), (_recognizer.Asked, (await TextOfAsync(id)).RecognitionAttempts));

        Assert.True(await RecognizeAsync());
        Assert.Equal("слова", (await TextOfAsync(id)).Text);
    }

    [Fact]
    public async Task Two_processes_never_read_one_scan_and_one_that_died_leaves_it_to_the_others()
    {
        var id = await AddAsync("scan.png");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Meanwhile = async () =>
        {
            _recognizer.Meanwhile = null;
            Assert.False(await RecognizeAsync());

            // The first one took so long that the scan counts as left: another reads it, and the late answer is nobody's.
            World.Clock.Now += TimeSpan.FromHours(1);
            _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "друге читання");
            Assert.True(await RecognizeAsync());
            _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "запізніла відповідь");
        };

        Assert.True(await RecognizeAsync());

        Assert.Equal("друге читання", (await TextOfAsync(id)).Text);
        Assert.Equal(2, _recognizer.Asked);
    }

    [Fact]
    public async Task The_scans_beyond_those_of_a_day_wait()
    {
        _ = await AddAsync("first.png");
        _ = await AddAsync("second.png");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "слова");

        Assert.True(await RecognizeAsync(filesPerDay: 1));
        Assert.False(await RecognizeAsync(filesPerDay: 1));
        World.Clock.Now += TimeSpan.FromDays(1);
        Assert.True(await RecognizeAsync(filesPerDay: 1));

        Assert.Equal(2, (await FindAsync("слова")).Count);
    }

    [Fact]
    public async Task A_round_goes_through_the_scans_and_a_service_that_is_away_costs_them_no_attempt()
    {
        _ = await AddAsync("first.png");
        var second = await AddAsync("second.png");
        _ = await SearchIndex.RunAsync(World);
        _recognizer.Answer = static () => new RecognitionAnswer(RecognitionVerdict.Recognized, "слова");
        await using var services = new ServiceCollection()
            .AddMetrics()
            .AddSingleton<OdcMetrics>()
            .AddScoped<OrganizationContext>()
            .AddScoped(_ => World.OpenContext())
            .AddScoped(provider => Indexer(provider.GetRequiredService<OrganizationDbContext>(), 200, provider.GetRequiredService<OdcMetrics>()))
            .BuildServiceProvider();
        var factory = services.GetRequiredService<IMeterFactory>();
        var counted = new List<(long Count, string? Outcome)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (ReferenceEquals(instrument.Meter.Scope, factory) && instrument.Name == "odc.files.recognized")
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, count, tags, _) => counted.Add((count, (string?)tags[0].Value)));
        listener.Start();
        using var maintenance = new MaintenanceState(services.GetRequiredService<IServiceScopeFactory>(), World.Clock, NullLogger<MaintenanceState>.Instance);
        using var service = new ScanIndexingService(
            World.As(World.AuthorA).Get<OrganizationRegistry>(),
            new OrganizationScopes(services.GetRequiredService<IServiceScopeFactory>(), new OrganizationSchema(), NullLogger<OrganizationScopes>.Instance),
            _recognizer,
            Options.Create(new SearchOptions()),
            Options.Create(new RecognitionOptions { Enabled = true }),
            new MaintenancePause(maintenance, Options.Create(new MaintenanceOptions()), World.Clock),
            World.Clock,
            NullLogger<ScanIndexingService>.Instance);

        _recognizer.IsAway = true;
        Assert.Equal(0, await service.RunOnceAsync(Token));
        Assert.Equal(0, (await TextOfAsync(second)).RecognitionAttempts);

        _recognizer.IsAway = false;
        Assert.Equal(2, await service.RunOnceAsync(Token));
        Assert.Equal([(1L, "recognized"), (1L, "recognized")], counted);
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Details?.Contains("слова", StringComparison.Ordinal) == true);
        Assert.Equal(2, (await FindAsync("слова")).Count);
    }

    /// <summary>
    /// Registers a document whose file is what its name says: a picture, a PDF with one word or a text.
    /// </summary>
    /// <param name="name">The name of the file.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> AddAsync(string name)
    {
        byte[] bytes = Path.GetExtension(name) switch
        {
            // The name too, so no two pictures are the same file.
            ".png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Encoding.ASCII.GetBytes(name)],
            ".pdf" when name.StartsWith("torn", StringComparison.Ordinal) => Encoding.ASCII.GetBytes($"%PDF-1.4 nothing of {name}"),
            ".pdf" => File.ReadAllBytes(Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "fixtures", "processing", "stamp.pdf")),
            _ => Encoding.UTF8.GetBytes("Звичайний текст"),
        };
        var file = new FileUpload(new MemoryStream(bytes), name, "application/octet-stream", bytes.Length);
        var id = (await World.As(World.AuthorA).SendAsync(Create([World.SignerA], false, file: file, title: "Документ"))).Ok();
        World.Clock.Now += TimeSpan.FromSeconds(1);
        return id;
    }

    /// <summary>
    /// Has one scan read, as another process does: on a connection of its own.
    /// </summary>
    /// <param name="filesPerDay">The scans of a day.</param>
    /// <returns>Whether to go on.</returns>
    private async Task<bool> RecognizeAsync(int filesPerDay = 200)
    {
        await using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        await using var db = World.OpenContext();
        return await Indexer(db, filesPerDay, new OdcMetrics(services.GetRequiredService<IMeterFactory>())).RunAsync(Token);
    }

    /// <summary>
    /// Has the scans read until none is due.
    /// </summary>
    /// <param name="filesPerDay">How many scans of the organization are read in 24 hours.</param>
    /// <returns>How many requests it took.</returns>
    private async Task<int> RecognizeAllAsync(int filesPerDay = 200)
    {
        var before = _recognizer.Asked;
        while (await RecognizeAsync(filesPerDay))
        {
        }

        return _recognizer.Asked - before;
    }

    /// <summary>
    /// The work on the scans of a database.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="filesPerDay">The scans of a day.</param>
    /// <param name="metrics">Counts the outcomes.</param>
    /// <returns>The work.</returns>
    private ScanIndexer Indexer(OrganizationDbContext db, int filesPerDay, OdcMetrics metrics)
        => new(
            db,
            _files ?? World.Files,
            _recognizer,
            Options.Create(new RecognitionOptions { Enabled = true, FilesPerDay = filesPerDay, MaxPages = _maxPages }),
            metrics,
            World.Clock,
            NullLogger<ScanIndexer>.Instance);

    /// <summary>
    /// Finds documents by their texts as the author.
    /// </summary>
    /// <param name="search">The words.</param>
    /// <returns>The rows.</returns>
    private async Task<IReadOnlyList<DocumentListItemDto>> FindAsync(string search)
        => (await World.As(World.AuthorA).SendAsync(new ListDocumentsQuery { Search = search, Content = true })).Ok().Items;

    /// <summary>
    /// Reads what is kept of a document's file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The row.</returns>
    private async Task<DocumentText> TextOfAsync(Guid id)
    {
        await using var db = World.OpenContext();
        return await db.DocumentTexts.AsNoTracking().SingleAsync(t => t.DocumentId == id, Token);
    }

    /// <summary>
    /// A service whose answers the test gives.
    /// </summary>
    private sealed class Recognizer : ITextRecognizer
    {
        /// <summary>
        /// Gets or sets the answer.
        /// </summary>
        public Func<RecognitionAnswer> Answer { get; set; } = static () => new RecognitionAnswer(RecognitionVerdict.Unavailable);

        /// <summary>
        /// Gets or sets what happens while a scan is read.
        /// </summary>
        public Func<Task>? Meanwhile { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether nobody answers.
        /// </summary>
        public bool IsAway { get; set; }

        /// <summary>
        /// Gets how many scans were sent.
        /// </summary>
        public int Asked { get; private set; }

        /// <summary>
        /// Gets the first page and the most pages each request asked for.
        /// </summary>
        public List<(int First, int Most)> Parts { get; } = [];

        /// <summary>
        /// Gets the name of the picture each request sent (the pictures of these tests hold their names).
        /// </summary>
        public List<string> Files { get; } = [];

        /// <inheritdoc />
        public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(!IsAway);

        /// <inheritdoc />
        public async Task<RecognitionAnswer> RecognizeAsync(Stream content, long length, int firstPage, int maxPages, CancellationToken cancellationToken)
        {
            Asked++;
            Parts.Add((firstPage, maxPages));
            var sent = new byte[length];
            _ = await content.ReadAtLeastAsync(sent, sent.Length, throwOnEndOfStream: false, cancellationToken);
            Files.Add(sent.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) ? Encoding.ASCII.GetString(sent.AsSpan(8)) : string.Empty);
            if (Meanwhile is { } meanwhile)
            {
                await meanwhile();
            }

            return Answer();
        }

        /// <inheritdoc />
        public Task<RecognitionAnswer> RecognizeLinesAsync(Stream content, long length, int maxPages, TimeSpan timeLimit, CancellationToken cancellationToken)
            => RecognizeAsync(content, length, 1, maxPages, cancellationToken);
    }
}
