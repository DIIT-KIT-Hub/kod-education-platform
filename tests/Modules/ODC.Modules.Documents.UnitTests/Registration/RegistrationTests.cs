using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Packages.Commands.RemoveAnnex;
using ODC.Modules.Documents.Documents.Packages.Commands.UpdateAnnex;
using ODC.Modules.Documents.Documents.Packages.Queries.ListAnnexes;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;
using ODC.Modules.Documents.Registration.Commands.DeleteRegistrationJournal;
using ODC.Modules.Documents.Registration.Commands.RegisterDocument;
using ODC.Modules.Documents.Registration.Commands.UpdateDocumentRegistration;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Queries.ExportJournal;
using ODC.Modules.Documents.Registration.Queries.GetDocumentRegistration;
using ODC.Modules.Documents.Registration.Queries.ListAwaitingRegistration;
using ODC.Modules.Documents.Registration.Queries.ListJournalEntries;
using ODC.Modules.Documents.Registration.Services;
using ODC.Modules.Documents.SignerGroups.Commands.CreateSignerGroup;
using ODC.Modules.Documents.SignerGroups.Commands.UpdateSignerGroup;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Registration;

/// <summary>
/// The registration of documents through the pipeline: types numbered at their registration, registrations by hand, the
/// journals of units and what a book shows to whom.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class RegistrationTests(PostgresDatabase database) : RegistrationTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_document_numbered_at_its_registration_gets_the_index_when_its_route_ends()
    {
        await NumberOnRegistrationAsync(BuiltInRegistrationJournals.Internal);
        var id = await RegisterAsync(true, World.SignerA);

        var draft = (await Member(World.AuthorA).SendAsync(new GetDocumentRegistrationQuery(id))).Ok();
        Assert.Null((await GetAsync(World.AuthorA, id)).RegistrationNumber);
        Assert.Null(draft.Registration);
        Assert.False(draft.Awaits);

        (await SignAsync(World.SignerA, id)).Ok();

        var signed = await GetAsync(World.AuthorA, id);
        Assert.Equal((DocumentStatus.Signed, "ВН-2026/000001"), (signed.Status, signed.RegistrationNumber));
        Assert.Equal(DateOnly.FromDateTime(World.Clock.Now.UtcDateTime), signed.RegisteredOn);
        var line = Assert.Single((await ReadAsync(World.RegistrarA, BuiltInRegistrationJournals.Internal)).Items);
        Assert.Equal(("ВН-2026/000001", (Guid?)id), (line.Index, line.DocumentId));
        Assert.Null(line.Registrar);
        Assert.Contains(AuditActions.DocumentRegistered, World.Audit.Actions());
    }

    [Fact]
    public async Task Without_a_journal_a_signed_document_waits_for_a_registrar()
    {
        await NumberOnRegistrationAsync(journal: null);
        var id = await RegisterAsync(true, World.SignerA);
        (await SignAsync(World.SignerA, id)).Ok();

        Assert.Null((await GetAsync(World.AuthorA, id)).RegistrationNumber);
        Assert.Equal(id, Assert.Single((await Member(World.RegistrarA).SendAsync(new ListAwaitingRegistrationQuery(new PageRequest()))).Items).Id);
        var state = (await Member(World.RegistrarA).SendAsync(new GetDocumentRegistrationQuery(id))).Ok();
        Assert.True(state is { Awaits: true, CanRegister: true });
        Assert.DoesNotContain(state.Journals, static j => j.Flow == DocumentFlow.Incoming);

        Assert.True((await TakeInAsync(id, BuiltInRegistrationJournals.Outgoing, new RegistrationFacts(CorrespondentName: "Міністерство"))).IsSuccess);

        Assert.Equal("ВИХ-2026/000001", (await GetAsync(World.AuthorA, id)).RegistrationNumber);
        Assert.Empty((await Member(World.RegistrarA).SendAsync(new ListAwaitingRegistrationQuery(new PageRequest()))).Items);
        Assert.Equal(ErrorType.Validation, (await TakeInAsync(id, BuiltInRegistrationJournals.Outgoing)).Failure());
    }

    [Fact]
    public async Task The_documents_that_wait_for_a_registrar_sort_by_every_column()
    {
        await NumberOnRegistrationAsync(journal: null);
        var first = await CompleteAsync(World.AuthorA, "Висновок", World.World.AHr.Id);
        var second = await CompleteAsync(World.SignerA2, "Акт", World.World.A.Id);
        var third = await CompleteAsync(World.AuthorA, "Бюджет", World.World.AHr.Id);

        Assert.Equal([second, third, first], await ListAsync("title", false));
        Assert.Equal([first, third, second], await ListAsync("title", true));
        Assert.Equal(second, (await ListAsync("unit", false))[0]);
        Assert.Equal(second, (await ListAsync("unit", true))[^1]);
        Assert.Equal([first, second, third], await ListAsync("completed", false));
        Assert.Equal([third, second, first], await ListAsync("completed", true));

        // Without an order of the person's, and by a key that is none, the one that waits longest comes first.
        Assert.Equal([first, second, third], await ListAsync(null, false));
        Assert.Equal([first, second, third], await ListAsync("number", true));

        async Task<Guid> CompleteAsync(User author, string title, Guid unit)
        {
            Pass(TimeSpan.FromMinutes(5));
            var id = (await World.As(author).SendAsync(Create([World.SignerA], submit: true, unit: unit, title: title))).Ok();
            (await SignAsync(World.SignerA, id)).Ok();
            return id;
        }

        async Task<List<Guid>> ListAsync(string? sortBy, bool descending)
        {
            var paging = new PageRequest { SortBy = sortBy, Descending = descending };
            return [.. (await Member(World.RegistrarA).SendAsync(new ListAwaitingRegistrationQuery(paging))).Items.Select(static d => d.Id)];
        }
    }

    [Fact]
    public async Task A_journal_that_cannot_take_the_document_never_keeps_a_signature_back()
    {
        var journal = await OpenJournalAsync("DEV", DocumentFlow.Internal, World.World.SDev.Id);
        await NumberOnRegistrationAsync(journal);
        var id = await RegisterAsync(true, World.SignerA);

        // The journal is for another unit: the document is signed all the same and waits.
        (await SignAsync(World.SignerA, id)).Ok();

        var signed = await GetAsync(World.AuthorA, id);
        Assert.Equal(DocumentStatus.Signed, signed.Status);
        Assert.Null(signed.RegistrationNumber);
    }

    [Fact]
    public async Task Every_reader_copes_with_a_document_that_has_no_number()
    {
        await NumberOnRegistrationAsync(journal: null);
        var id = await RegisterAsync(true, World.SignerA);
        (await SignAsync(World.SignerA, id)).Ok();

        var exported = (await Member(World.RegistrarA).SendAsync(new ExportDocumentsQuery(new ListDocumentsQuery(), ReportFormat.Csv))).Ok();
        using var reader = new StreamReader(exported.Content);
        Assert.Contains("Наказ про відпустки", await reader.ReadToEndAsync(Token), StringComparison.Ordinal);
        Assert.Contains(World.Audit.Entries, static e => e.Details?.Contains(Document.NoNumber, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task A_registered_document_stays_and_its_facts_change()
    {
        var id = await ReceiveAsync("5");

        Assert.False((await Member(World.RegistrarA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);
        Assert.True((await Member(World.RegistrarA).SendAsync(new UpdateDocumentRegistrationCommand(id, Letter("6") with { SheetCount = 3 }))).IsSuccess);

        var registration = (await Member(World.RegistrarA).SendAsync(new GetDocumentRegistrationQuery(id))).Ok().Registration;
        Assert.Equal(("ВХ-2026/000001", "6", 3), (registration?.Index, registration?.CorrespondentNumber, registration?.SheetCount));
        Assert.Contains(AuditActions.DocumentRegistrationChanged, World.Audit.Actions());
    }

    [Fact]
    public async Task Nobody_registers_what_they_do_not_see_or_outside_their_units()
    {
        var id = await RegisterAsync(true, World.SignerA);
        var desk = World.Person("desk@example.com", "Мельник", "Марія", World.World.AHr, World.Desk);
        var command = new RegisterDocumentCommand(id, BuiltInRegistrationJournals.Internal, new RegistrationFacts(), null);

        Assert.Equal(ErrorType.NotFound, (await Member(desk).SendAsync(command)).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.AuthorA).SendAsync(command)).Failure());

        // A journal of incoming documents takes only what was received.
        Assert.Equal(ErrorType.Validation, (await TakeInAsync(id, BuiltInRegistrationJournals.Incoming)).Failure());
    }

    [Fact]
    public async Task A_journal_of_some_units_takes_only_their_documents()
    {
        var journal = await OpenJournalAsync("DEV", DocumentFlow.Incoming, World.World.SDev.Id);

        Assert.Equal(ErrorType.Validation, (await Member(World.RegistrarA).SendAsync(Incoming(Letter("1"), journal))).Failure());

        var own = await OpenJournalAsync("HR", DocumentFlow.Incoming, World.World.AHr.Id);
        Assert.True((await Member(World.RegistrarA).SendAsync(Incoming(Letter("1"), own))).IsSuccess);
        Assert.Equal("HR-2026/000001", Assert.Single((await ReadAsync(World.RegistrarA, own)).Items).Index);
        Assert.Equal(RegistrationJournalDesk.InUseErrorCode, (await Member(World.RegistrarA).SendAsync(new DeleteRegistrationJournalCommand(own))).Error?.Code);
        Assert.True((await Member(World.RegistrarA).SendAsync(new DeleteRegistrationJournalCommand(journal))).IsSuccess);
    }

    [Fact]
    public async Task A_book_names_every_index_and_tells_nothing_of_what_the_reader_does_not_see()
    {
        await ReceiveAsync("55-А");
        var desk = World.Person("desk@example.com", "Мельник", "Марія", World.World.AHr, World.Desk);
        var own = (await Member(desk).SendAsync(Incoming(Letter("56-Б")))).Ok();

        var book = await ReadAsync(desk, BuiltInRegistrationJournals.Incoming);
        Assert.Equal([true, false], book.Items.Select(static e => e.IsWithheld));
        var hidden = book.Items[0];
        Assert.Equal("ВХ-2026/000001", hidden.Index);
        Assert.Null(hidden.DocumentId);
        Assert.All([hidden.Title, hidden.Summary, hidden.Correspondent, hidden.CorrespondentNumber, hidden.Registrar], static text => Assert.Null(text));
        Assert.Equal(own, book.Items[1].DocumentId);

        // Every line has an identifier of its own, which tells nothing but the place in the book.
        Assert.Equal(["2026-1", "2026-2"], book.Items.Select(static e => e.Id));

        // Neither the search nor the correspondent finds a hidden line by what it withholds.
        Assert.Empty((await ReadAsync(desk, BuiltInRegistrationJournals.Incoming, new JournalFilterDto { Search = "55-А" })).Items);
        Assert.Equal(own, Assert.Single((await ReadAsync(desk, BuiltInRegistrationJournals.Incoming, new JournalFilterDto { Correspondent = "промінь" })).Items).DocumentId);
        Assert.Equal(2, (await ReadAsync(World.RegistrarA, BuiltInRegistrationJournals.Incoming, new JournalFilterDto { Correspondent = "промінь" })).TotalCount);

        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new ListJournalEntriesQuery(BuiltInRegistrationJournals.Incoming, new JournalFilterDto()))).Failure());
    }

    [Fact]
    public async Task A_book_is_sorted_by_every_column_and_leaves_withheld_lines_last()
    {
        // The desk sees its own two documents; the first line, the registrar's, is withheld from it.
        await ReceiveAsync("55-А");
        var desk = World.Person("desk@example.com", "Мельник", "Марія", World.World.AHr, World.Desk);
        (await Member(desk).SendAsync(Incoming(Letter("56-Б", "Агрофірма")))).Ok();
        (await Member(desk).SendAsync(Incoming(Letter("57-В", "Школа")))).Ok();
        string[] turn = ["2026-1", "2026-2", "2026-3"];
        string[] back = ["2026-3", "2026-2", "2026-1"];

        Assert.Equal(turn, await OrderAsync(World.RegistrarA, "index", descending: false));
        Assert.Equal(back, await OrderAsync(World.RegistrarA, "index", descending: true));
        Assert.Equal(["2026-2", "2026-1", "2026-3"], await OrderAsync(World.RegistrarA, "correspondent", descending: false));
        Assert.Equal(["2026-3", "2026-1", "2026-2"], await OrderAsync(World.RegistrarA, "correspondent", descending: true));
        Assert.Equal(turn, await OrderAsync(World.RegistrarA, "summary", descending: false));
        Assert.Equal(back, await OrderAsync(World.RegistrarA, "summary", descending: true));
        Assert.Equal(turn, await OrderAsync(World.RegistrarA, "registrar", descending: false));
        Assert.Equal(["2026-2", "2026-3", "2026-1"], await OrderAsync(World.RegistrarA, "registrar", descending: true));

        // Lines of one day and of one state stand by their indexes whichever way the column goes.
        foreach (var column in new[] { "day", "status" })
        {
            Assert.Equal(turn, await OrderAsync(World.RegistrarA, column, descending: false));
            Assert.Equal(turn, await OrderAsync(World.RegistrarA, column, descending: true));
        }

        // The place of a withheld line tells nothing of what it withholds.
        foreach (var column in new[] { "correspondent", "summary", "status", "registrar" })
        {
            Assert.Equal("2026-1", (await OrderAsync(desk, column, descending: false))[^1]);
            Assert.Equal("2026-1", (await OrderAsync(desk, column, descending: true))[^1]);
        }

        Assert.Equal(back, await OrderAsync(desk, "correspondent", descending: true));

        async Task<List<string>> OrderAsync(User reader, string sortBy, bool descending)
            => [.. (await ReadAsync(reader, BuiltInRegistrationJournals.Incoming, new JournalFilterDto { SortBy = sortBy, Descending = descending })).Items.Select(static e => e.Id)];
    }

    [Fact]
    public async Task An_export_withholds_the_same_and_is_audited()
    {
        await ReceiveAsync("55-А");
        var desk = World.Person("desk@example.com", "Мельник", "Марія", World.World.AHr, World.Desk);

        var file = (await Member(desk).SendAsync(new ExportJournalQuery(BuiltInRegistrationJournals.Incoming, new JournalExportRequestDto(ReportFormat.Csv)))).Ok();

        using var reader = new StreamReader(file.Content, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(Token);
        Assert.Contains("ВХ-2026/000001", text, StringComparison.Ordinal);
        Assert.DoesNotContain("55-А", text, StringComparison.Ordinal);
        Assert.Contains(AuditActions.RegistrationBookExported, World.Audit.Actions());
    }

    [Fact]
    public async Task An_export_names_the_act_a_document_was_destroyed_by()
    {
        // Review R13-F03: the page of the journal says so, and the file said that the document cannot be seen.
        var id = await ReceiveAsync("55-Б");
        var act = new DestructionAct(2026, 7, null, World.RegistrarA.Id, World.Clock.Now);
        World.Db.DestructionActs.Add(act);
        var kept = new CaseFile(2020, new CaseFileDetails("01-07", "Листування", World.World.A.Id, new CaseRetention(CaseRetentionKind.Years, 5), null, null));
        World.Db.Set<CaseFile>().Add(kept);
        World.Db.DestroyedDocuments.Add(new DestroyedDocument(await World.Db.Documents.Include(static d => d.DocumentType).SingleAsync(d => d.Id == id, Token), kept.Id, act.Id, World.Clock.Now));
        await World.Db.SaveChangesAsync(Token);
        var desk = World.Person("desk2@example.com", "Мельник", "Ольга", World.World.AHr, World.Desk);

        var file = (await Member(desk).SendAsync(new ExportJournalQuery(BuiltInRegistrationJournals.Incoming, new JournalExportRequestDto(ReportFormat.Csv)))).Ok();

        using var reader = new StreamReader(file.Content, Encoding.UTF8);
        Assert.Contains("Знищено за актом 2026/7", await reader.ReadToEndAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Journals_added_at_the_same_moment_never_pass_the_limit_together()
    {
        var builtIn = await World.Db.Set<RegistrationJournal>().CountAsync(Token);
        await FillAsync(Enumerable.Range(1, RegistrationJournal.MaxJournals - 1 - builtIn).Select(static i => new RegistrationJournal($"J{i}", $"Журнал {i}", DocumentFlow.Internal)));

        var results = await SendAtOnceAsync(
            World.RegistrarA,
            static i => new CreateRegistrationJournalCommand($"N{i}", $"Новий журнал {i}", DocumentFlow.Internal, new RegistrationJournalSettingsDto(null, 100, true, [])));

        AssertOneFits(results, "registration_journal_limit");
        Assert.Equal(RegistrationJournal.MaxJournals, await World.Db.Set<RegistrationJournal>().CountAsync(Token));
    }

    [Fact]
    public async Task A_route_the_upkeep_ends_registers_the_document()
    {
        // Review R9-E04: the step was filled by whoever had acted already, and nobody registered the document.
        await NumberOnRegistrationAsync(BuiltInRegistrationJournals.Internal);
        var group = (await World.As(World.RegistrarA).SendAsync(new CreateSignerGroupCommand("Каса", [World.OutsiderA.Id]))).Ok();
        RouteStage addressed = new([new RouteParticipant(Guid.Empty, ParticipantRole.Approve, new RouteAddress(RouteSourceKind.Group, group, null, string.Empty))]);
        var id = (await World.As(World.AuthorA).SendAsync(new CreateDocumentCommand(
            "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, [RouteOf.Stage((World.ReaderA.Id, ParticipantRole.Approve)), addressed], Cades, true, Upload()))).Ok();
        var sent = (await GetAsync(World.ReaderA, id)).SubmittedAt!.Value;
        Assert.True((await World.As(World.ReaderA).SendAsync(new ApproveDocumentCommand(id, sent, null))).IsSuccess);

        Assert.True((await World.As(World.RegistrarA).SendAsync(new UpdateSignerGroupCommand(group, "Каса", [World.ReaderA.Id]))).IsSuccess);
        Assert.Equal(1, await World.As(World.RegistrarA).Get<RouteUpkeep>().RunAsync(Token));

        var card = await GetAsync(World.AuthorA, id);
        Assert.Equal((DocumentStatus.Approved, "ВН-2026/000001"), (card.Status, card.RegistrationNumber));
    }

    [Fact]
    public async Task An_annex_of_a_registered_letter_stays()
    {
        // Review R9-E07: the file of the letter was protected, and those received with it were not.
        var letter = await ReceiveAsync("5");
        var annex = (await Member(World.RegistrarA).SendAsync(new AddAnnexCommand(letter, Upload("annex.pdf")))).Ok();

        Assert.Equal(ErrorType.Validation, (await Member(World.RegistrarA).SendAsync(new RemoveAnnexCommand(letter, annex))).Failure());
        var revision = await RevisionAsync(annex);
        Assert.Equal(
            ErrorType.Validation,
            (await Member(World.RegistrarA).SendAsync(new UpdateAnnexCommand(letter, annex, revision, "Специфікація", null, BuiltInDocumentTypes.Letter, [], Upload("another.pdf")))).Failure());

        // What is told of it may still be corrected.
        Assert.True((await Member(World.RegistrarA).SendAsync(new UpdateAnnexCommand(letter, annex, revision, "Специфікація", null, BuiltInDocumentTypes.Letter, []))).IsSuccess);
    }

    [Fact]
    public async Task An_annex_put_to_a_received_document_by_mistake_may_be_taken_off()
    {
        // Review R9-F02: somebody else's scan stayed until the case was destroyed.
        var document = await ReceiveAsync("57-В");
        World.Clock.Now += TimeSpan.FromMinutes(1);
        var registrar = Member(World.RegistrarA);
        var late = (await registrar.SendAsync(new AddAnnexCommand(document, Upload("passport.pdf")))).Ok();
        Assert.False(Assert.Single((await registrar.SendAsync(new ListAnnexesQuery(document))).Ok()).IsReceived);

        Assert.True((await registrar.SendAsync(new RemoveAnnexCommand(document, late))).IsSuccess);
        Assert.Contains(World.Audit.Entries, static e => e.Action == AuditActions.DocumentAnnexRemoved && e.Details!.Contains("SHA-256", StringComparison.Ordinal));

        // What came with the letter stays as it came.
        var received = (await registrar.SendAsync(new AddAnnexCommand(document, Upload("list.pdf")))).Ok();
        _ = await World.Db.Documents.Where(d => d.Id == received).ExecuteUpdateAsync(static s => s.SetProperty(static d => d.CreatedAt, static d => d.CreatedAt.AddDays(-1)), TestContext.Current.CancellationToken);
        Assert.True(Assert.Single((await Member(World.RegistrarA).SendAsync(new ListAnnexesQuery(document))).Ok()).IsReceived);
        Assert.Equal(ErrorType.Validation, (await Member(World.RegistrarA).SendAsync(new RemoveAnnexCommand(document, received))).Failure());
    }
}
