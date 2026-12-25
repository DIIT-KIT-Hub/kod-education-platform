using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Queries.CheckIncomingDuplicate;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Scanning;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Registration;

/// <summary>
/// The indexes of the journals on PostgreSQL: a counter without gaps, a new year, registrations at the same moment, and a
/// document of a correspondent registered once.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class JournalNumberTests(PostgresDatabase database) : RegistrationTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_journal_counts_from_one_every_kyiv_year()
    {
        await ReceiveAsync("1");
        await ReceiveAsync("2");

        // Half an hour after midnight in Kyiv the UTC year is still the old one.
        World.Clock.Now = new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);
        await ReceiveAsync("3");

        var book = await ReadAsync(World.RegistrarA, BuiltInRegistrationJournals.Incoming);
        Assert.Equal(["ВХ-2026/000001", "ВХ-2026/000002", "ВХ-2027/000001"], book.Items.Select(static e => e.Index));
        Assert.Equal(new DateOnly(2027, 1, 1), book.Items[^1].RegisteredOn);
    }

    [Fact]
    public async Task Registrations_at_the_same_moment_leave_no_gaps()
    {
        var contexts = Enumerable.Range(0, 8).Select(_ => World.OpenContext()).ToList();
        try
        {
            var sessions = contexts.ConvertAll(context => World.As(World.RegistrarA, context));
            var results = await Task.WhenAll(sessions.Select((session, i) => session.SendAsync(Incoming(Letter($"{i}")))));

            Assert.All(results, static r => Assert.True(r.IsSuccess, r.Error?.Message));
            var indexes = await Dated.Documents.AsNoTracking().Select(static d => d.RegistrationNumber).Order().ToListAsync(Token);
            Assert.Equal(Enumerable.Range(1, 8).Select(static n => $"ВХ-2026/{n:D6}"), indexes);
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task The_same_document_sent_twice_at_once_is_registered_once_and_leaves_no_gap()
    {
        var contexts = Enumerable.Range(0, 4).Select(_ => World.OpenContext()).ToList();
        try
        {
            var sessions = contexts.ConvertAll(context => World.As(World.RegistrarA, context));
            var results = await Task.WhenAll(sessions.Select(session => session.SendAsync(Incoming(Letter("17/1")))));

            Assert.Single(results, static r => r.IsSuccess);
            Assert.All(results.Where(static r => !r.IsSuccess), static r => Assert.Equal(RegistrationDesk.DuplicateErrorCode, r.Error?.Code));
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync();
            }
        }

        // The files of the refused ones are gone and the next document takes the next index.
        Assert.Single(World.Files.Stored);
        await ReceiveAsync("18/1");
        Assert.Equal(["ВХ-2026/000001", "ВХ-2026/000002"], (await ReadAsync(World.RegistrarA, BuiltInRegistrationJournals.Incoming)).Items.Select(static e => e.Index));
    }

    [Fact]
    public async Task A_duplicate_is_found_whatever_the_case_and_named_by_its_index()
    {
        var first = await ReceiveAsync("ab-5");
        var again = Letter("AB-5", "тов «промінь»");

        var refused = await Member(World.RegistrarA).SendAsync(Incoming(again));
        Assert.Equal(ErrorType.Conflict, refused.Failure());
        Assert.Equal(RegistrationDesk.DuplicateErrorCode, refused.Error?.Code);
        Assert.Contains("ВХ-2026/000001", refused.Error?.Message, StringComparison.Ordinal);

        Assert.Equal(first, (await Member(World.RegistrarA).SendAsync(new CheckIncomingDuplicateQuery(again))).Ok().Duplicate?.DocumentId);
        Assert.Null((await Member(World.RegistrarA).SendAsync(new CheckIncomingDuplicateQuery(Letter("ab-6")))).Ok().Duplicate);

        // Whoever does not see the document is told the index, never the document.
        var desk = World.Person("desk@example.com", "Мельник", "Марія", World.World.AHr, World.Desk);
        var told = (await Member(desk).SendAsync(new CheckIncomingDuplicateQuery(again))).Ok().Duplicate;
        Assert.Equal("ВХ-2026/000001", told?.Index);
        Assert.Null(told?.DocumentId);
    }

    [Fact]
    public async Task A_refused_document_takes_no_index_and_keeps_no_file()
    {
        World.StorageQuotas.DocumentsPersonMegabytes = 0;
        Assert.Equal(StorageQuota.ErrorCode, (await Member(World.RegistrarA).SendAsync(Incoming(Letter("1")))).Error?.Code);
        World.StorageQuotas.DocumentsPersonMegabytes = 100;

        World.Scanner.IsConfigured = true;
        World.Scanner.Answer = ScanResult.Unavailable("clamd did not answer in time");
        Assert.Equal(UploadScan.UnavailableCode, (await Member(World.RegistrarA).SendAsync(Incoming(Letter("1")))).Error?.Code);
        World.Scanner.IsConfigured = false;

        // Nobody named: a mistake of the registrar.
        Assert.Equal(ErrorType.Validation, (await Member(World.RegistrarA).SendAsync(Incoming(new RegistrationFacts()))).Failure());
        Assert.Empty(World.Files.Stored);

        await ReceiveAsync("1");
        Assert.Equal("ВХ-2026/000001", Assert.Single((await ReadAsync(World.RegistrarA, BuiltInRegistrationJournals.Incoming)).Items).Index);
    }
}
