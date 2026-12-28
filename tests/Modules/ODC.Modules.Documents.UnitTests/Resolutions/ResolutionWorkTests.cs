using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Resolutions.Commands.CancelResolution;
using ODC.Modules.Documents.Resolutions.Commands.ChangeAssignees;
using ODC.Modules.Documents.Resolutions.Commands.ChangeControl;
using ODC.Modules.Documents.Resolutions.Commands.CreateResolution;
using ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;
using ODC.Modules.Documents.Resolutions.Commands.ReturnReport;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Queries.GetDocumentResolutions;
using ODC.Modules.Documents.Resolutions.Queries.SearchAssignees;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.Substitution.Commands.RecordAbsence;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Resolutions;

/// <summary>
/// Resolutions through the pipeline: who writes, reads, reports and decides, and what a document opens to them.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ResolutionWorkTests(PostgresDatabase database) : ResolutionTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_resolution_opens_the_document_while_it_names_the_person()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        Assert.False(await SeesAsync(World.ReaderA, document));

        var id = (await WriteAsync(Head, document, Today.AddDays(5), Leads(World.ReaderA), Told(World.SignerA2))).Ok();
        Assert.True(await SeesAsync(World.ReaderA, document));
        Assert.True(await SeesAsync(World.SignerA2, document));
        Assert.Equal([document], await WithMyResolutionsAsync(World.ReaderA));
        Assert.Empty(await WithMyResolutionsAsync(World.SignerA2));
        Assert.Contains((World.ReaderA.Id, NotificationKind.ResolutionAssigned), Notified());

        Assert.True((await Member(Head).SendAsync(new ChangeAssigneesCommand(id, [Leads(World.ReaderA)], await ResolutionRevisionAsync(id)))).IsSuccess);
        Assert.False(await SeesAsync(World.SignerA2, document));

        Assert.True((await Member(Head).SendAsync(new CancelResolutionCommand(id, "Уже не потрібно", await ResolutionRevisionAsync(id)))).IsSuccess);
        Assert.False(await SeesAsync(World.ReaderA, document));
        Assert.Contains(AuditActions.ResolutionCancelled, World.Audit.Actions());
    }

    [Fact]
    public async Task A_report_is_returned_given_again_and_accepted()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today, Leads(World.ReaderA))).Ok();

        Assert.True((await ReportAsync(World.ReaderA, id)).IsSuccess);
        Assert.Contains((Head.Id, NotificationKind.ResolutionReported), Notified());
        Assert.True((await Member(Head).SendAsync(new ReturnReportCommand(id, World.ReaderA.Id, "Додайте копію", await ResolutionRevisionAsync(id)))).IsSuccess);
        Assert.Contains((World.ReaderA.Id, NotificationKind.ResolutionReturned), Notified());

        var returned = Assert.Single((await SectionAsync(World.ReaderA, document)).Items);
        var part = Assert.Single(returned.Assignees);
        Assert.Equal((ResolutionPartState.Returned, "Додайте копію", true), (part.State, part.ReturnReason, part.CanReport));
        Assert.False(returned.CanDecide);

        Assert.True((await ReportAsync(World.ReaderA, id)).IsSuccess);
        Assert.True((await AcceptAsync(Head, id, World.ReaderA)).IsSuccess);

        var done = Assert.Single((await SectionAsync(World.ReaderA, document)).Items);
        Assert.Equal((ResolutionState.Done, false, false), (done.State, done.IsOverdue, done.IsLate));
        Assert.Contains((World.ReaderA.Id, NotificationKind.ResolutionDone), Notified());
        Assert.True(await SeesAsync(World.ReaderA, document));
        Assert.Empty(await WithMyResolutionsAsync(World.ReaderA));
        Assert.Equal(
            [AuditActions.ResolutionCreated, AuditActions.ResolutionReported, AuditActions.ResolutionReturned, AuditActions.ResolutionReported, AuditActions.ResolutionAccepted],
            World.Audit.Actions().Where(static a => a.StartsWith("resolutions.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Parts_handed_on_end_before_the_resolution_above_them()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today.AddDays(5), Leads(World.ReaderA), Helps(World.UnitViewerHr))).Ok();
        Assert.Equal(ErrorType.Forbidden, (await DelegateAsync(World.UnitViewerHr, id, null, Leads(World.SignerA2))).Failure());
        var part = (await DelegateAsync(World.ReaderA, id, null, Leads(World.SignerA2))).Ok();

        Assert.True((await ReportAsync(World.ReaderA, id)).IsSuccess);
        Assert.Equal(ResolutionDesk.OpenBelowErrorCode, (await AcceptAsync(Head, id, World.ReaderA)).Error?.Code);
        Assert.Equal(ResolutionDesk.OpenBelowErrorCode, (await Member(Head).SendAsync(new CancelResolutionCommand(id, null, await ResolutionRevisionAsync(id)))).Error?.Code);

        // Whoever was given only the part reads only it, though its author answers for the whole.
        var theirs = Assert.Single((await SectionAsync(World.SignerA2, document)).Items);
        Assert.Equal((part, (Guid?)null, 0), (theirs.Id, theirs.ParentId, theirs.Level));
        Assert.Equal([0, 1], (await SectionAsync(Head, document)).Items.Select(static r => r.Level));

        Assert.True((await ReportAsync(World.SignerA2, part)).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await AcceptAsync(Head, part, World.SignerA2)).Failure());
        Assert.True((await AcceptAsync(World.ReaderA, part, World.SignerA2)).IsSuccess);
        Assert.True((await AcceptAsync(Head, id, World.ReaderA)).IsSuccess);
    }

    [Fact]
    public async Task Only_whoever_may_write_over_the_unit_writes_and_only_on_a_document_that_was_sent()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        Assert.Equal(ErrorType.Forbidden, (await WriteAsync(World.AuthorA, document, null, Leads(World.ReaderA))).Failure());
        Assert.Equal(ErrorType.NotFound, (await WriteAsync(World.ReaderA, document, null, Leads(World.SignerA))).Failure());
        Assert.Equal(ErrorType.NotFound, (await WriteAsync(Head, Guid.NewGuid(), null, Leads(World.ReaderA))).Failure());
        Assert.Equal(ResolutionDesk.PersonErrorCode, (await WriteAsync(Head, document, null, Leads(World.OutsiderA))).Error?.Code);
        Assert.Equal(ErrorType.Validation, (await WriteAsync(Head, document, Today.AddDays(-1), Leads(World.ReaderA))).Failure());

        await RefuseAsync(document, World.SignerA);
        Assert.Equal(ResolutionDesk.ClosedErrorCode, (await WriteAsync(Head, document, null, Leads(World.ReaderA))).Error?.Code);
        Assert.False((await SectionAsync(Head, document)).CanCreate);

        var found = (await Member(Head).SendAsync(new SearchAssigneesQuery(null))).Ok();
        Assert.DoesNotContain(found, p => p.Id == Head.Id || p.Id == World.OutsiderA.Id);
    }

    [Fact]
    public async Task A_guest_reads_and_changes_no_resolution()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today, Leads(World.SignerA))).Ok();
        var revision = await ResolutionRevisionAsync(id);

        var section = (await Guest(World.SignerA).SendAsync(new GetDocumentResolutionsQuery(document))).Ok();
        Assert.Empty(section.Items);
        Assert.False(section.CanCreate);
        Assert.Empty((await Guest(World.SignerA).SendAsync(new ListDocumentsQuery { WithMyResolutions = true })).Ok().Items);
        Assert.Empty((await Guest(World.SignerA).SendAsync(new SearchAssigneesQuery(null))).Ok());
        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerA).SendAsync(new CancelResolutionCommand(id, null, revision))).Failure());
        var draft = new ResolutionDraft("Текст", null, false, [Leads(World.ReaderA)]);
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerA).SendAsync(new CreateResolutionCommand(document, draft))).Failure());

        // A resolution opens nothing to somebody who works here no more.
        Assert.Equal(ErrorType.NotFound, (await Guest(World.ReaderA).SendAsync(new GetDocumentResolutionsQuery(document))).Failure());
    }

    [Fact]
    public async Task A_change_of_what_the_person_did_not_see_is_refused()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today, Leads(World.ReaderA))).Ok();
        var seen = await ResolutionRevisionAsync(id);
        Assert.True((await Member(Head).SendAsync(new MoveResolutionDueCommand(id, Today.AddDays(2), "Чекаємо на лист", seen))).IsSuccess);

        Assert.Equal("concurrency", (await Member(Head).SendAsync(new ChangeControlCommand(id, false, seen))).Error?.Code);
        var moved = Assert.Single(Assert.Single((await SectionAsync(Head, document)).Items).DueChanges);
        Assert.Equal(((DateOnly?)Today, Today.AddDays(2), "Чекаємо на лист"), (moved.PreviousDueOn, moved.DueOn, moved.Reason));

        // Two changes at the same moment: the row's own version refuses the second.
        await using var first = World.OpenContext();
        await using var second = World.OpenContext();
        (await first.Resolutions.SingleAsync(r => r.Id == id, Token)).SetControl(false, "Причина", Head.Id, World.Clock.Now);
        (await second.Resolutions.SingleAsync(r => r.Id == id, Token)).SetControl(false, "Причина", Head.Id, World.Clock.Now);
        await first.SaveChangesAsync(Token);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Token));
    }

    [Fact]
    public async Task Others_change_nothing_and_whoever_manages_the_documents_may()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today, Leads(World.ReaderA))).Ok();
        var revision = await ResolutionRevisionAsync(id);

        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new CancelResolutionCommand(id, null, revision))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new MoveResolutionDueCommand(id, Today.AddDays(1), "Причина", revision))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await ReportAsync(Head, id, World.ReaderA)).Failure());

        // The author of the document reads its resolutions; whoever is only on its route finds none.
        Assert.Single((await SectionAsync(World.AuthorA, document)).Items);
        Assert.Empty((await SectionAsync(World.SignerA, document)).Items);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new CancelResolutionCommand(id, null, revision))).Failure());

        Assert.True((await Member(World.RegistrarA).SendAsync(new ChangeControlCommand(id, false, revision, "Причина"))).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await AcceptAsync(World.RegistrarA, id, World.ReaderA)).Failure());
    }

    [Fact]
    public async Task A_substitute_reports_in_place_of_whoever_is_away()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today.AddDays(2), Leads(World.ReaderA))).Ok();
        Assert.False(await SeesAsync(World.SignerA2, document));
        (await Member(World.ReaderA).SendAsync(new RecordAbsenceCommand(World.ReaderA.Id, World.SignerA2.Id, Today, Today.AddDays(3), null))).Ok();

        Assert.True(await SeesAsync(World.SignerA2, document));
        Assert.Equal([document], await WithMyResolutionsAsync(World.SignerA2));
        Assert.True((await ReportAsync(World.SignerA2, id, World.ReaderA)).IsSuccess);

        var part = Assert.Single(Assert.Single((await SectionAsync(Head, document)).Items).Assignees);
        Assert.Equal((World.ReaderA.Id, World.SignerA2.Id), (part.Person.Id, part.ReportedBy!.Id));
    }

    [Fact]
    public async Task A_report_names_only_documents_its_author_sees()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var hidden = await RegisterAsync(submit: true, World.SignerA2);
        var id = (await WriteAsync(Head, document, null, Leads(World.SignerA))).Ok();

        Assert.Equal(ErrorType.Validation, (await ReportAsync(World.SignerA, id, null, hidden)).Failure());
        Assert.Equal(ErrorType.Validation, (await ReportAsync(World.SignerA, id, null, document)).Failure());
        var answer = await RegisterAsync(submit: true, World.SignerA);
        Assert.True((await ReportAsync(World.SignerA, id, null, answer)).IsSuccess);

        var part = Assert.Single(Assert.Single((await SectionAsync(Head, document)).Items).Assignees);
        Assert.Equal(answer, Assert.Single(part.Answers).DocumentId);
    }

    [Fact]
    public async Task The_erasure_of_a_person_takes_the_reasons_written_to_them()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, null, Leads(World.ReaderA))).Ok();
        await ReportAsync(World.ReaderA, id);
        await Member(Head).SendAsync(new ReturnReportCommand(id, World.ReaderA.Id, "Ірино, додайте копію", await ResolutionRevisionAsync(id)));

        await using var db = World.OpenContext();
        await new ResolutionTraces().ForgetAsync(db, [World.ReaderA.Id], Token);
        await db.SaveChangesAsync(Token);

        Assert.Null((await db.ResolutionAssignees.AsNoTracking().SingleAsync(Token)).ReturnReason);
    }

    [Fact]
    public async Task Resolutions_written_at_the_same_moment_never_pass_the_limit_of_a_document_together()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        await FillAsync(Enumerable.Range(1, Resolution.MaxPerDocument - 1)
            .Select(i => new Resolution(document, null, Head.Id, $"Доручення {i}", null, false, [Leads(World.ReaderA)], World.Clock.Now)));

        var results = await SendAtOnceAsync(Head, i => new CreateResolutionCommand(document, new ResolutionDraft($"Нове доручення {i}", null, false, [Leads(World.ReaderA)])));

        AssertOneFits(results, ResolutionDesk.LimitErrorCode);
        Assert.Equal(Resolution.MaxPerDocument, await World.Db.Set<Resolution>().CountAsync(r => r.DocumentId == document, Token));
    }

    private async Task<bool> SeesAsync(User reader, Guid document) => (await Member(reader).SendAsync(new GetDocumentQuery(document))).IsSuccess;

    private async Task<List<Guid>> WithMyResolutionsAsync(User reader)
        => [.. (await Member(reader).SendAsync(new ListDocumentsQuery { WithMyResolutions = true })).Ok().Items.Select(static d => d.Id)];

    private List<(Guid UserId, NotificationKind Kind)> Notified() => [.. World.NotificationEvents.Received.Select(static r => (r.UserId, r.Notification.Kind))];
}
