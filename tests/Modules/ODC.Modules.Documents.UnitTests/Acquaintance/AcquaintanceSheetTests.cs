using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Acquaintance.Commands.AddNewEmployees;
using ODC.Modules.Documents.Acquaintance.Commands.CloseAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.RemindAcquaintance;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;
using ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;
using ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;
using ODC.Modules.Documents.Acquaintance.Queries.PrintAcquaintanceSheet;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.PrintedForms.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Acquaintance;

/// <summary>
/// The sheet of a round with its numbers, pages and files, and the reminders: once a day, whoever asks for them.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AcquaintanceSheetTests(PostgresDatabase database) : AcquaintanceTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_sheet_counts_and_filters_its_people()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Unit(Laboratory.Id), Named(World.SignerS)])).Ok();
        await ConfirmAsync(LabReader, document, round);

        var sheet = (await Member(World.AuthorA).SendAsync(new GetAcquaintanceSheetQuery(document, round))).Ok();
        Assert.Equal((3, 1), (sheet.Round.Recipients, sheet.Round.Acknowledged));
        var unit = Assert.Single(sheet.Units, u => u.Id == Laboratory.Id);
        Assert.Equal((2, 1), (unit.Recipients, unit.Acknowledged));

        var done = await ListAsync(document, round, null, AcquaintanceEntryState.Acknowledged);
        Assert.Equal(LabReader.Id, Assert.Single(done.Items).Person.Id);
        var elsewhere = await ListAsync(document, round, World.World.SDev.Id, null);
        Assert.Equal(World.SignerS.Id, Assert.Single(elsewhere.Items).Person.Id);
    }

    [Fact]
    public async Task The_sheet_has_a_hundred_people_a_page()
    {
        for (var i = 0; i < 120; i++)
        {
            World.Person($"page{i}@example.com", $"Особа{i:000}", "Людина", Workshop, World.Reader, save: false);
        }

        await World.Db.SaveChangesAsync(Token);
        await World.World.Master.SaveChangesAsync(Token);
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Unit(Workshop.Id)])).Ok();

        var first = await ListAsync(document, round, null, null);
        var second = await ListAsync(document, round, null, null, 2);

        Assert.Equal((121, 100, 21), (first.TotalCount, first.Items.Count, second.Items.Count));
        Assert.Empty(first.Items.Select(static i => i.Id).Intersect(second.Items.Select(static i => i.Id)));
    }

    [Fact]
    public async Task The_sheet_belongs_to_whoever_keeps_the_rounds()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.SignerA), Named(World.SignerS)])).Ok();

        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerS).SendAsync(new GetAcquaintanceSheetQuery(document, round))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new GetAcquaintanceSheetQuery(document, Guid.CreateVersion7()))).Failure());
    }

    [Fact]
    public async Task An_export_holds_the_filtered_people_and_is_audited()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA), Named(World.SignerS)])).Ok();
        await ConfirmAsync(World.ReaderA, document, round);

        var file = (await Member(World.AuthorA).SendAsync(new ExportAcquaintanceQuery(document, round, ReportFormat.Csv, null, AcquaintanceEntryState.Acknowledged))).Ok();

        using var reader = new StreamReader(file.Content, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(Token);
        Assert.Contains("Іваненко", text, StringComparison.Ordinal);
        Assert.Contains(Sha256, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Гончар", text, StringComparison.Ordinal);
        Assert.Contains(AuditActions.AcquaintanceExported, World.Audit.Actions());
    }

    [Fact]
    public async Task The_printed_sheet_holds_the_filtered_people_under_the_facts_of_the_round()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Unit(Laboratory.Id), Named(World.SignerS)], new DateOnly(2026, 10, 24))).Ok();
        await ConfirmAsync(LabReader, document, round);
        var number = (await GetAsync(World.AuthorA, document)).RegistrationNumber;

        var whole = (await Member(World.AuthorA).SendAsync(new PrintAcquaintanceSheetQuery(document, round, null, null))).Ok();
        Assert.Equal((PrintedBlocks.FileName("acquaintance", number) + ".pdf", "application/pdf"), (whole.FileName, whole.ContentType));
        var text = await SavedFiles.PdfTextAsync(whole);
        string[] phrases =
        [
            "Лист ознайомлення",
            $"Реєстраційний номер {number}",
            $"SHA-256 {Sha256}",
            "Ознайомитися до 24.10.2026",
            "Підсумок Ознайомилися 1 з 3",
            "Марченко Марко",
            "Гончар Галина",
            "Ще не ознайомлено",
        ];
        Assert.All(phrases, phrase => Assert.True(SavedFiles.Holds(text, phrase), $"The sheet does not say «{phrase}»."));

        var filtered = await SavedFiles.PdfTextAsync((await Member(World.AuthorA).SendAsync(new PrintAcquaintanceSheetQuery(document, round, Laboratory.Id, AcquaintanceEntryState.Acknowledged))).Ok());
        Assert.True(SavedFiles.Holds(filtered, $"{Laboratory.Name} · Ознайомилися"));
        Assert.True(SavedFiles.Holds(filtered, "Марченко Марко"));
        Assert.False(SavedFiles.Holds(filtered, "Гончар"));
    }

    [Fact]
    public async Task The_printed_sheet_belongs_to_whoever_keeps_the_rounds()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.SignerA), Named(World.SignerS)])).Ok();

        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerS).SendAsync(new PrintAcquaintanceSheetQuery(document, round, null, null))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new PrintAcquaintanceSheetQuery(document, round, null, null))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new PrintAcquaintanceSheetQuery(document, Guid.CreateVersion7(), null, null))).Failure());
    }

    [Fact]
    public async Task A_keeper_reminds_once_a_day()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA)])).Ok();
        Assert.True((await RemindAsync(document, round)).IsSuccess);
        Assert.Equal("acquaintance_reminded", (await RemindAsync(document, round)).Error!.Code);

        Pass(TimeSpan.FromDays(1));
        Assert.True((await RemindAsync(document, round)).IsSuccess);

        Pass(TimeSpan.FromDays(1));
        await ConfirmAsync(World.ReaderA, document, round);
        Assert.Equal(ErrorType.Validation, (await RemindAsync(document, round)).Error!.Type);
    }

    [Fact]
    public async Task The_cabinet_reminds_ahead_on_the_last_day_and_when_it_is_late_but_never_twice_a_day()
    {
        // Begun on the 21st: the last day is the 24th.
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA)], new DateOnly(2026, 10, 24))).Ok();
        Assert.Equal(0, await RunAsync());

        At(23);
        Assert.Equal(1, await RunAsync());
        Assert.Equal(0, await RunAsync());
        Assert.Equal("acquaintance_reminded", (await RemindAsync(document, round)).Error!.Code);
        At(24);
        Assert.Equal(1, await RunAsync());
        At(26);
        Assert.Equal(1, await RunAsync());

        await using var db = World.OpenContext();
        Assert.Equal(
            [AcquaintanceNoticeKind.Ahead, AcquaintanceNoticeKind.DueDay, AcquaintanceNoticeKind.Overdue],
            await db.AcquaintanceNotices.OrderBy(static n => n.Day).Select(static n => n.Kind).ToListAsync(Token));

        await ConfirmAsync(World.ReaderA, document, round);
        At(27);
        Assert.Equal(0, await RunAsync());
    }

    [Fact]
    public async Task A_person_has_one_unread_notification_of_a_round_and_none_once_it_is_over()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA), Named(World.SignerS)], new DateOnly(2026, 10, 24))).Ok();
        Assert.Equal([NotificationKind.DocumentToAcquaint], await ToldAsync(World.ReaderA, round));

        // Opening the document answers nothing.
        Assert.True(await SeesAsync(World.ReaderA, document));
        Assert.Equal([NotificationKind.DocumentToAcquaint], await ToldAsync(World.ReaderA, round));

        At(26);
        var reaction = Member(World.RegistrarA).Get<IEnumerable<IDomainEventHandler<AcquaintanceReminderDue>>>().OfType<AcquaintanceNotifications>().Single();
        await reaction.HandleAsync(new AcquaintanceReminderDue(round, World.Clock.Now), Token);
        Assert.Equal([NotificationKind.AcquaintanceOverdue], await ToldAsync(World.ReaderA, round));

        await ConfirmAsync(World.ReaderA, document, round);
        Assert.Empty(await ToldAsync(World.ReaderA, round));
        Assert.Single(await ToldAsync(World.SignerS, round));
        await Member(World.AuthorA).SendAsync(new CloseAcquaintanceCommand(document, round));
        Assert.Empty(await ToldAsync(World.SignerS, round));
    }

    [Fact]
    public async Task Nobody_is_asked_to_read_an_annulled_document()
    {
        // Review R9-E11: people were asked for what the cabinet then refused.
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Unit(Laboratory.Id)])).Ok();
        await AnnulAsync(document);

        Assert.Equal(AcquaintanceDesk.AnnulledCode, (await RemindAsync(document, round)).Error?.Code);
        Assert.Equal(AcquaintanceDesk.AnnulledCode, (await Member(World.AuthorA).SendAsync(new AddNewEmployeesCommand(document, round))).Error?.Code);
        Assert.Equal(AcquaintanceDesk.AnnulledCode, (await ConfirmAsync(LabReader, document, round)).Error?.Code);
    }

    /// <summary>
    /// Sets the clock to noon of a day of October 2026.
    /// </summary>
    /// <param name="day">The day.</param>
    private void At(int day) => World.Clock.Now = new DateTimeOffset(2026, 10, day, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Runs a round of the reminders on a context of its own.
    /// </summary>
    /// <returns>How many rounds were reminded of.</returns>
    private async Task<int> RunAsync()
    {
        await using var db = World.OpenContext();
        return await new AcquaintanceReminders(db, Options.Create(new DeadlineOptions()), World.Clock).RunAsync(Token);
    }

    /// <summary>
    /// Annuls a document as an executed act does.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <returns>A task.</returns>
    private async Task AnnulAsync(Guid documentId)
    {
        await using var db = World.OpenContext();
        _ = await db.Documents.Where(d => d.Id == documentId).ExecuteUpdateAsync(
            static s => s.SetProperty(static d => d.Status, DocumentStatus.Annulled).SetProperty(static d => d.AnnulledAt, static d => d.CompletedAt),
            Token);
    }

    /// <summary>
    /// The author asks to remind.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <returns>The answer.</returns>
    private Task<Result> RemindAsync(Guid documentId, Guid roundId) => Member(World.AuthorA).SendAsync(new RemindAcquaintanceCommand(documentId, roundId));

    /// <summary>
    /// Reads a page of the sheet as the author.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="unitId">Only people of this unit.</param>
    /// <param name="state">Only people in this state.</param>
    /// <param name="page">The page.</param>
    /// <returns>The entries of that page.</returns>
    private async Task<PagedResult<AcquaintanceEntryDto>> ListAsync(Guid documentId, Guid roundId, Guid? unitId, AcquaintanceEntryState? state, int page = 1)
        => (await Member(World.AuthorA).SendAsync(new ListAcquaintanceEntriesQuery(documentId, roundId, unitId, state, page))).Ok();

    /// <summary>
    /// The unread notifications of a person about a round.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="roundId">The round.</param>
    /// <returns>Their kinds.</returns>
    private async Task<List<NotificationKind>> ToldAsync(User user, Guid roundId)
    {
        await using var db = World.OpenContext();
        return await db.Set<Notification>().Where(n => n.UserId == user.Id && n.EntityId == roundId && n.ReadAt == null).Select(static n => n.Kind).ToListAsync(Token);
    }
}
