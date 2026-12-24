using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Queries.GetDocumentsOverview;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The deadlines through the pipeline: who moves one and who is told, the overdue filter and the order of the register, and
/// the overview of the documents one manages.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentDeadlineTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The day the tests move a deadline to.
    /// </summary>
    private static readonly DateOnly Later = new(2026, 11, 2);

    [Fact]
    public async Task The_author_moves_the_deadline_and_the_participants_are_told_why()
    {
        var id = await SendAsync("Наказ", Stage(3, World.SignerA), Stage(5, World.SignerA2));
        var card = await CardAsync(World.AuthorA, id);
        Assert.Equal((true, 3, DeadlineRules.After(World.Clock.Now, 3)), (card.Actions.CanMoveDeadline, card.Stages[0].DaysLimit, card.Stages[0].DueAt));
        Assert.Equal((5, null), (card.Stages[1].DaysLimit, card.Stages[1].DueAt));
        Pass(TimeSpan.FromHours(1));

        Assert.True((await MoveAsync(World.AuthorA, id)).IsSuccess);

        var moved = await CardAsync(World.SignerA, id);
        Assert.Equal((false, DeadlineRules.EndOf(Later)), (moved.Actions.CanMoveDeadline, moved.Stages[0].DueAt));
        Assert.Contains(AuditActions.DocumentDeadlineMoved, World.Audit.Actions());
        var told = Assert.Single(World.NotificationEvents.Received, static r => r.Notification.Kind == NotificationKind.DocumentDeadlineMoved);
        Assert.Equal((World.SignerA.Id, "2026-11-02", "Керівник у відпустці"), (told.UserId, told.Notification.Code, told.Notification.Preview));

        var history = (await Member(World.SignerA).SendAsync(new GetDocumentHistoryQuery(id))).Ok();
        var entry = Assert.Single(history.Events, static e => e.Type == DocumentHistoryEventType.DeadlineMoved);
        Assert.Equal((World.AuthorA.Id, DeadlineRules.EndOf(Later), "Керівник у відпустці"), (entry.Actor?.Id, entry.DueAt, entry.Note));
    }

    [Fact]
    public async Task Only_the_author_and_whoever_manages_the_document_move_its_deadline()
    {
        var id = await SendAsync("Наказ", Stage(3, World.SignerA, World.SignerB));

        Assert.Equal(ErrorType.Forbidden, (await MoveAsync(World.SignerA, id)).Failure());
        Assert.Equal(ErrorType.Forbidden, (await MoveAsync(Guest(World.SignerB), id)).Failure());
        Assert.Equal(ErrorType.Forbidden, (await MoveAsync(World.ReaderA, id)).Failure());
        Assert.Equal(ErrorType.NotFound, (await MoveAsync(World.SignerS, id)).Failure());
        Assert.Equal(ErrorType.NotFound, (await MoveAsync(World.AuthorA, Guid.NewGuid(), World.Clock.Now)).Failure());
        Assert.True((await MoveAsync(World.RegistrarA, id)).IsSuccess);

        // The author hears of what a manager did.
        Assert.Contains(World.NotificationEvents.Received, r => r.UserId == World.AuthorA.Id && r.Notification.Kind == NotificationKind.DocumentDeadlineMoved);
    }

    [Fact]
    public async Task A_deadline_is_moved_only_on_the_stage_that_was_shown()
    {
        var id = await SendAsync("Наказ", Stage(3, World.SignerA), Stage(5, World.SignerA2));
        var shown = await ShownAsync(id);
        Assert.True((await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(id, shown, null))).IsSuccess);

        var refused = (await Member(World.AuthorA).SendAsync(new MoveDeadlineCommand(id, Later, "Причина", shown, 1))).Error;
        Assert.Equal((ErrorType.Conflict, RouteDecisions.DocumentChangedCode), (refused!.Type, refused.Code));
        Assert.Equal(ErrorType.Conflict, (await Member(World.AuthorA).SendAsync(new MoveDeadlineCommand(id, Later, "Причина", shown.AddMinutes(-1), 2))).Failure());
        Assert.DoesNotContain(AuditActions.DocumentDeadlineMoved, World.Audit.Actions());

        Assert.True((await Member(World.AuthorA).SendAsync(new MoveDeadlineCommand(id, Later, "Причина", shown, 2))).IsSuccess);
    }

    [Fact]
    public async Task The_register_finds_the_overdue_documents_and_sorts_by_the_deadline()
    {
        var late = await SendAsync("Прострочений", Stage(1, World.SignerA));
        var free = await SendAsync("Без строку", Stage(null, World.SignerA));
        var soon = await SendAsync("Зі строком", Stage(10, World.SignerA));
        var done = await SendAsync("Погоджений", Stage(1, World.SignerA));
        Assert.True((await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(done, await ShownAsync(done), null))).IsSuccess);
        Assert.Empty(await FindAsync(new ListDocumentsQuery { Overdue = true }));

        Pass(TimeSpan.FromDays(3));

        Assert.Equal([late], await FindAsync(new ListDocumentsQuery { Overdue = true }));
        Assert.Empty(await FindAsync(new ListDocumentsQuery { Overdue = true }, World.SignerS));
        Assert.Equal([late, soon, free], await FindAsync(new ListDocumentsQuery { Status = DocumentStatus.InSigning, SortBy = "due" }));
        Assert.Equal([soon, late, free], await FindAsync(new ListDocumentsQuery { Status = DocumentStatus.InSigning, SortBy = "due", Descending = true }));
    }

    [Fact]
    public async Task A_saved_route_keeps_the_days_of_its_stages()
    {
        var author = Member(World.AuthorA);
        (await author.SendAsync(new CreateSavedRouteCommand("Накази", false, new SignatureChoiceDto(null, null, null), [Stage(3, World.SignerA), Stage(null, World.SignerA2)]))).Ok();

        var route = Assert.Single(await author.SendAsync(new ListSavedRoutesQuery()));

        Assert.Equal([3, null], route.Stages.Select(static s => s.DaysLimit));
    }

    [Fact]
    public async Task The_overview_counts_what_the_manager_sees_and_whom_it_waits_for()
    {
        var late = await SendAsync("Прострочений", Stage(1, World.SignerA));
        Pass(TimeSpan.FromHours(1));
        var second = await SendAsync("Другий", Stage(1, World.SignerA, World.SignerA2));
        foreach (var hours in new[] { 1, 3, 8 })
        {
            var id = await SendAsync("Погоджений", Stage(null, World.ReaderA));
            var shown = await ShownAsync(id);
            Pass(TimeSpan.FromHours(hours));
            Assert.True((await Member(World.ReaderA).SendAsync(new ApproveDocumentCommand(id, shown, null))).IsSuccess);
        }

        Pass(TimeSpan.FromDays(3));
        var overview = (await Member(World.RegistrarA).SendAsync(new GetDocumentsOverviewQuery(30))).Ok();

        Assert.Equal((2, 2, 3), (overview.InWork, overview.Overdue, overview.Finished));
        Assert.Equal(4 * 3600, overview.AverageSeconds!.Value, 1.0);
        Assert.Equal(3 * 3600, overview.MedianSeconds!.Value, 1.0);
        Assert.Equal([late, second], overview.LongestWaiting.Select(static d => d.Id));
        Assert.Equal([World.SignerA.Id, World.SignerA2.Id], overview.LongestWaiting[1].WaitingFor.Select(static p => p.Id));
        Assert.Equal([(World.SignerA.Id, 2), (World.SignerA2.Id, 1)], overview.MostOverdue.Select(static p => (p.Person.Id, p.Count)));

        // Out of the period, the finished ones count no more.
        Pass(TimeSpan.FromDays(40));
        var month = (await Member(World.RegistrarA).SendAsync(new GetDocumentsOverviewQuery(30))).Ok();
        Assert.Equal((0, null, null), (month.Finished, month.AverageSeconds, month.MedianSeconds));
        Assert.Equal(3, (await Member(World.RegistrarA).SendAsync(new GetDocumentsOverviewQuery(90))).Ok().Finished);
    }

    [Fact]
    public async Task The_overview_is_for_managers_and_for_the_offered_periods()
    {
        Assert.Equal(ErrorType.Forbidden, (await Member(World.AuthorA).SendAsync(new GetDocumentsOverviewQuery(30))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new GetDocumentsOverviewQuery(30))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(World.RegistrarA).SendAsync(new GetDocumentsOverviewQuery(31))).Failure());

        var empty = (await Member(World.RegistrarA).SendAsync(new GetDocumentsOverviewQuery(365))).Ok();
        Assert.Equal((0, 0, 0), (empty.InWork, empty.Overdue, empty.Finished));
        Assert.Empty(empty.LongestWaiting);
        Assert.Empty(empty.MostOverdue);
    }

    /// <summary>
    /// A stage of people who approve.
    /// </summary>
    /// <param name="days">Its deadline in days.</param>
    /// <param name="people">The people.</param>
    /// <returns>The stage.</returns>
    private static RouteStage Stage(int? days, params User[] people)
        => RouteOf.Stage([.. people.Select(static p => (p.Id, ParticipantRole.Approve))]) with { DaysLimit = days };

    /// <summary>
    /// Sends a document of author A.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="stages">The route.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> SendAsync(string title, params RouteStage[] stages)
        => (await Member(World.AuthorA).SendAsync(new CreateDocumentCommand(title, null, BuiltInDocumentTypes.Order, World.World.AHr.Id, stages, Cades, true, Upload()))).Ok();

    /// <summary>
    /// Reads a card.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="id">The document.</param>
    /// <returns>The card.</returns>
    private async Task<DocumentDetailsDto> CardAsync(User user, Guid id) => (await Member(user).SendAsync(new GetDocumentQuery(id))).Ok();

    /// <summary>
    /// When a document was sent.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The moment its card shows.</returns>
    private async Task<DateTimeOffset> ShownAsync(Guid id) => (await CardAsync(World.AuthorA, id)).SubmittedAt!.Value;

    /// <summary>
    /// Moves the deadline of the first stage as a person at work in A.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="id">The document.</param>
    /// <param name="shown">When it was sent (read when left out).</param>
    /// <returns>The result.</returns>
    private async Task<Result> MoveAsync(User user, Guid id, DateTimeOffset? shown = null)
    {
        var sent = shown ?? await ShownAsync(id);
        return await Member(user).SendAsync(new MoveDeadlineCommand(id, Later, "Керівник у відпустці", sent, 1));
    }

    /// <summary>
    /// Moves the deadline of the first stage in a session.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="id">The document.</param>
    /// <returns>The result.</returns>
    private async Task<Result> MoveAsync(DocumentWorld.Session session, Guid id)
        => await session.SendAsync(new MoveDeadlineCommand(id, Later, "Причина", await ShownAsync(id), 1));

    /// <summary>
    /// Finds documents in the register.
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="user">Who looks (the document manager of A by default).</param>
    /// <returns>The documents in their order.</returns>
    private async Task<List<Guid>> FindAsync(ListDocumentsQuery query, User? user = null)
        => [.. (await Member(user ?? World.RegistrarA).SendAsync(query with { Scope = DocumentScope.Accessible })).Ok().Items.Select(static d => d.Id)];
}
