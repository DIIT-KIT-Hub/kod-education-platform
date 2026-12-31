using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.DeclineApproval;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Comments.Commands.AddDocumentComment;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Approvals, their refusals and acknowledgements through the pipeline: who may decide, what is audited, who is told and
/// what waits for whom.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class RouteDecisionTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    private const ParticipantRole Sign = ParticipantRole.Sign;
    private const ParticipantRole Approve = ParticipantRole.Approve;
    private const ParticipantRole Acknowledge = ParticipantRole.Acknowledge;
    private const ParticipantRole Inform = ParticipantRole.Inform;

    [Fact]
    public async Task An_approval_only_route_ends_approved_and_each_is_told_what_is_asked()
    {
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, Approve)), RouteOf.Stage((World.ReaderA.Id, Acknowledge), (World.SignerA2.Id, Inform)));
        Assert.Equal([(World.SignerA.Id, NotificationKind.DocumentToApprove)], Told());
        Assert.Equal(ParticipantRole.Approve, await AwaitedRoleAsync(World.SignerA, id));
        Assert.Null(await AwaitedRoleAsync(World.ReaderA, id));

        var card = await GetAsync(World.SignerA, id);
        Assert.Equal([true, false], card.Stages.Select(static s => s.IsCurrent));
        Assert.Equal((true, false, false), (card.Actions.CanApprove, card.Actions.CanAcknowledge, card.Actions.CanSign));
        Assert.True((await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(id, card.SubmittedAt!.Value, "Без зауважень"))).IsSuccess);
        Assert.Contains(AuditActions.DocumentApproved, World.Audit.Actions());
        Assert.Contains((World.ReaderA.Id, NotificationKind.DocumentToAcknowledge), Told());
        Assert.Contains((World.SignerA2.Id, NotificationKind.DocumentForInformation), Told());

        // The home page counts what waits for the person, not only signatures.
        Assert.Equal(1, (await World.As(World.ReaderA).SendAsync(new GetDashboardQuery())).AwaitingMyDecision);
        Assert.True((await GetAsync(World.ReaderA, id)).Actions.CanAcknowledge);
        Assert.True((await World.As(World.ReaderA).SendAsync(new AcknowledgeDocumentCommand(id, card.SubmittedAt.Value))).IsSuccess);

        var done = await GetAsync(World.AuthorA, id);
        Assert.Equal(DocumentStatus.Approved, done.Status);
        Assert.Equal([(SignerStatus.Approved, "Без зауважень"), (SignerStatus.Acknowledged, null), (SignerStatus.Informed, null)], done.Participants().Select(static p => (p.Status, p.Comment)));
        Assert.Contains((World.AuthorA.Id, NotificationKind.DocumentApproved), Told());
        Assert.Contains(AuditActions.DocumentAcknowledged, World.Audit.Actions());
        var row = Assert.Single((await World.As(World.AuthorA).SendAsync(new ListDocumentsQuery { Status = DocumentStatus.Approved })).Ok().Items);
        Assert.Equal((id, 2, 2), (row.Id, row.SignedCount, row.SignersCount));
        Assert.Equal(1, Told().Count(t => t.UserId == World.SignerA2.Id));
    }

    [Fact]
    public async Task An_approved_document_tells_its_decisions_in_the_history_and_is_still_discussed()
    {
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, Approve)), RouteOf.Stage((World.ReaderA.Id, Acknowledge)));
        var sent = (await GetAsync(World.SignerA, id)).SubmittedAt!.Value;
        Assert.True((await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(id, sent, null))).IsSuccess);
        Assert.True((await World.As(World.ReaderA).SendAsync(new AcknowledgeDocumentCommand(id, sent))).IsSuccess);
        Assert.Equal(DocumentStatus.Approved, (await GetAsync(World.AuthorA, id)).Status);

        var history = (await World.As(World.AuthorA).SendAsync(new GetDocumentHistoryQuery(id))).Ok();
        Assert.Equal(World.SignerA.Id, Assert.Single(history.Events, static e => e.Type == DocumentHistoryEventType.Approved).Actor?.Id);
        Assert.Equal(World.ReaderA.Id, Assert.Single(history.Events, static e => e.Type == DocumentHistoryEventType.Acknowledged).Actor?.Id);
        Assert.Single(history.Events, static e => e.Type == DocumentHistoryEventType.Completed);
        Assert.DoesNotContain(history.Events, static e => e.Type == DocumentHistoryEventType.Signed);

        // A participant reads the decisions too, and the finished document takes comments like a signed one.
        var theirs = (await World.As(World.ReaderA).SendAsync(new GetDocumentHistoryQuery(id))).Ok();
        Assert.Contains(theirs.Events, static e => e.Type == DocumentHistoryEventType.Acknowledged);
        Assert.True((await World.As(World.ReaderA).SendAsync(new AddDocumentCommentCommand(id, "Ознайомлено, дякую"))).IsSuccess);
    }

    [Fact]
    public async Task A_refused_approval_returns_the_document_and_the_others_are_asked_no_more()
    {
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, Approve), (World.SignerA2.Id, Approve)));
        var shown = await ShownAsync(id);

        Assert.Equal(ErrorType.Validation, (await World.As(World.SignerA).SendAsync(new DeclineApprovalCommand(id, shown, " "))).Failure());
        Assert.True((await World.As(World.SignerA).SendAsync(new DeclineApprovalCommand(id, shown, "Немає бюджету"))).IsSuccess);

        Assert.Equal(DocumentStatus.Rejected, (await GetAsync(World.AuthorA, id)).Status);
        var told = Assert.Single(World.NotificationEvents.Received, static r => r.Notification.Kind == NotificationKind.DocumentRejected);
        Assert.Equal((World.AuthorA.Id, "Немає бюджету"), (told.UserId, told.Notification.Preview));
        Assert.Contains(AuditActions.DocumentApprovalDeclined, World.Audit.Actions());
        Assert.False(await World.Db.Set<Notification>().AsNoTracking().AnyAsync(n => n.UserId == World.SignerA2.Id && n.Kind == NotificationKind.DocumentToApprove && n.ReadAt == null, TestContext.Current.CancellationToken));
        Assert.Equal(ErrorType.Conflict, (await World.As(World.SignerA2).SendAsync(new ApproveDocumentCommand(id, shown, null))).Failure());
    }

    [Fact]
    public async Task Nobody_decides_out_of_turn_twice_in_another_role_or_on_what_they_do_not_see()
    {
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, Approve)), RouteOf.Stage((World.SignerA2.Id, Approve), (World.SignerS.Id, Sign)));
        var shown = await ShownAsync(id);

        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new ApproveDocumentCommand(id, shown, null))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(Guid.NewGuid(), shown, null))).Failure());
        Assert.Equal(ErrorType.Conflict, (await World.As(World.SignerA2).SendAsync(new ApproveDocumentCommand(id, shown, null))).Failure());
        Assert.Equal(ErrorType.Conflict, (await World.As(World.SignerA).SendAsync(new AcknowledgeDocumentCommand(id, shown))).Failure());
        Assert.False((await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).IsSuccess);
        Assert.True((await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(id, shown, null))).IsSuccess);
        Assert.Equal(ErrorType.Conflict, (await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(id, shown, null))).Failure());
    }

    [Fact]
    public async Task A_decision_belongs_to_the_sending_that_was_shown()
    {
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, Approve)));
        var shown = await ShownAsync(id);
        var author = World.As(World.AuthorA);
        Assert.True((await author.SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);
        World.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.True((await author.SendAsync(await SendingAsync(id))).IsSuccess);

        var refused = (await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(id, shown, null))).Error;

        Assert.Equal((ErrorType.Conflict, RouteDecisions.DocumentChangedCode), (refused!.Type, refused.Code));
        Assert.True((await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(id, await ShownAsync(id), null))).IsSuccess);
    }

    [Fact]
    public async Task Whoever_may_open_documents_may_be_asked_to_approve_and_nobody_else()
    {
        World.Db.Members.Include(static m => m.Positions).Single(m => m.Id == World.SignerA2.Id).SetPositions([]);
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        World.PermissionsElsewhere[World.SignerA2.Id] = new HashSet<string>();

        Assert.True((await TryAsync(RouteOf.Stage((World.ReaderA.Id, Approve)))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await TryAsync(RouteOf.Stage((World.OutsiderA.Id, Approve)))).Failure());
        Assert.Equal(ErrorType.Validation, (await TryAsync(RouteOf.Stage((World.OutsiderA.Id, Inform), (World.SignerA.Id, Sign)))).Failure());
        Assert.Equal(ErrorType.Validation, (await TryAsync(RouteOf.Stage((World.SignerA2.Id, Acknowledge)))).Failure());
        Assert.Equal(ErrorType.Validation, (await TryAsync(RouteOf.Stage((World.SignerA.Id, Inform)))).Failure());
    }

    [Fact]
    public async Task A_guest_approves_with_what_a_guest_holds()
    {
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, Approve)));
        var guest = World.As(World.SignerA, permissions: OrganizationPermissions.Participant, access: OrganizationAccess.Guest);

        Assert.True((await guest.SendAsync(new ApproveDocumentCommand(id, await ShownAsync(id), null))).IsSuccess);
        Assert.Equal(DocumentStatus.Approved, (await GetAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task A_draft_that_names_somebody_who_can_act_no_more_is_not_sent()
    {
        // Review R9-E05: the first would sign, and the document would wait for whoever left.
        var draft = await CreateAsync(submit: false, signers: [World.SignerA, World.SignerA2]);
        World.Db.Members.Include(static m => m.Positions).Single(m => m.Id == World.SignerA2.Id).SetPositions([]);
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        World.PermissionsElsewhere[World.SignerA2.Id] = new HashSet<string>();

        // The draft read what they held, which is kept for a minute: a change of positions forgets it.
        var author = World.As(World.AuthorA);
        author.Get<AccessCache>().Changed();
        var sent = await author.SendAsync(await SendingAsync(draft));

        Assert.Equal(ErrorType.Validation, sent.Failure());
    }

    [Fact]
    public async Task A_returned_document_is_sent_again_though_whoever_signed_it_left_since()
    {
        var id = await CreateAsync(signers: [World.SignerA, World.SignerA2]);
        (await SignAsync(World.SignerA, id)).Ok();
        Assert.True((await World.As(World.SignerA2).SendAsync(new RejectDocumentCommand(id, "Невірні дати"))).IsSuccess);
        World.Db.Members.Include(static m => m.Positions).Single(m => m.Id == World.SignerA.Id).SetPositions([]);
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        World.PermissionsElsewhere[World.SignerA.Id] = new HashSet<string>();

        // The signature stands under the unchanged file: nothing more is asked of its signer.
        Assert.True((await World.As(World.AuthorA).SendAsync(await SendingAsync(id))).IsSuccess);
        Assert.Equal(SignerStatus.Pending, (await GetAsync(World.AuthorA, id)).Participants().Single(p => p.UserId == World.SignerA2.Id).Status);
    }

    [Fact]
    public async Task A_draft_addressed_to_a_unit_switched_off_since_is_not_sent()
    {
        RouteStage addressed = new([new RouteParticipant(Guid.Empty, ParticipantRole.Approve, new RouteAddress(RouteSourceKind.Position, World.World.A.Id, World.Clerk.Id, string.Empty))]);
        var draft = (await World.As(World.AuthorA).SendAsync(new CreateDocumentCommand(
            "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Sign)), addressed], Cades, false, Upload()))).Ok();
        _ = await World.Db.OrganizationUnits.Where(u => u.Id == World.World.A.Id).ExecuteUpdateAsync(
            static s => s.SetProperty(static u => u.IsActive, false),
            TestContext.Current.CancellationToken);

        var sent = await World.As(World.AuthorA).SendAsync(await SendingAsync(draft));

        Assert.Equal(ErrorType.Validation, sent.Failure());
    }

    private Task<Result<Guid>> TryAsync(params RouteStage[] stages)
        => World.As(World.AuthorA).SendAsync(new CreateDocumentCommand("Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, stages, Cades, true, Upload()));

    private async Task<Guid> SendAsync(params RouteStage[] stages) => (await TryAsync(stages)).Ok();

    private async Task<DateTimeOffset> ShownAsync(Guid id) => (await GetAsync(World.AuthorA, id)).SubmittedAt!.Value;

    private async Task<ParticipantRole?> AwaitedRoleAsync(User person, Guid id)
        => (await World.As(person).SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Involved })).Ok().Items.Single(d => d.Id == id).AwaitedRole;

    private List<(Guid UserId, NotificationKind Kind)> Told() => [.. World.NotificationEvents.Received.Select(static r => (r.UserId, r.Notification.Kind))];
}
