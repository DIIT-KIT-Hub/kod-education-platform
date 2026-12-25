using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Substitution.Commands.EndAbsence;
using ODC.Modules.Documents.Substitution.Commands.RecordAbsence;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Substitution;

/// <summary>
/// A substitute acts for an absent participant: as themselves, only during the absence, and seeing only what they may act on.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class ActingForTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Today in Kyiv time on the clock of the world.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    [Fact]
    public async Task A_substitute_approves_for_the_absent_person_and_the_record_says_so()
    {
        await AbsentAsync(World.ReaderA, World.UnitViewerHr);
        var id = await SendAsync(RouteOf.Stage((World.ReaderA.Id, ParticipantRole.Approve)));
        var card = await GetAsync(World.UnitViewerHr, id);
        Assert.Equal(World.ReaderA.Id, card.ActingFor?.Person.Id);
        Assert.Contains((World.UnitViewerHr.Id, NotificationKind.DocumentToApprove), Told());
        Assert.Contains((World.ReaderA.Id, NotificationKind.DocumentToApprove), Told());

        Assert.True((await World.As(World.UnitViewerHr).SendAsync(new ApproveDocumentCommand(id, card.SubmittedAt!.Value, null))).IsSuccess);

        var done = await GetAsync(World.AuthorA, id);
        var place = Assert.Single(done.Participants());
        Assert.Equal((SignerStatus.Approved, World.UnitViewerHr.FullName), (place.Status, place.ActedBy));
        Assert.Contains((World.ReaderA.Id, NotificationKind.DocumentTaskDone), Told());
        var approved = Assert.Single((await World.As(World.AuthorA).SendAsync(new GetDocumentHistoryQuery(id))).Ok().Events, static e => e.Type == DocumentHistoryEventType.Approved);
        Assert.Equal(World.UnitViewerHr.Id, approved.Actor?.Id);
        Assert.NotNull(approved.OnBehalfOf);
        Assert.Contains(World.Audit.Entries, static e => e.Action == AuditActions.DocumentApproved && e.Details!.Contains("заміщення", StringComparison.Ordinal));
        Assert.Equal(ErrorType.Conflict, (await World.As(World.ReaderA).SendAsync(new ApproveDocumentCommand(id, card.SubmittedAt.Value, null))).Failure());
    }

    [Fact]
    public async Task A_substitute_signs_as_themselves_and_the_signature_names_whom_for()
    {
        await AbsentAsync(World.SignerA, World.SignerA2);
        var id = await CreateAsync(signers: [World.SignerA, World.SignerS]);
        Assert.True((await World.As(World.SignerA2).SendAsync(new BeginSigningTurnCommand(id))).IsSuccess);

        (await SignAsync(World.SignerA2, id)).Ok();

        var signature = Assert.Single((await GetAsync(World.AuthorA, id)).Signatures);
        Assert.Equal(World.SignerA.FullName, signature.ActedFor);
        var kept = await World.Db.Set<DocumentSignature>().AsNoTracking().SingleAsync(s => s.DocumentId == id, TestContext.Current.CancellationToken);
        Assert.Equal((World.SignerA2.Id, World.SignerA.Id), (kept.UserId, kept.ActedForUserId));

        // The chain goes on with the next stage as after any other signature.
        (await SignAsync(World.SignerS, id)).Ok();
        Assert.Equal(DocumentStatus.Signed, (await GetAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task The_absent_person_may_still_act_and_the_first_wins()
    {
        await AbsentAsync(World.SignerA, World.SignerA2);
        var id = await CreateAsync(signers: [World.SignerA]);

        (await SignAsync(World.SignerA, id)).Ok();

        Assert.Contains((World.SignerA2.Id, NotificationKind.DocumentTaskDone), Told());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new GetDocumentQuery(id))).Failure());
    }

    [Fact]
    public async Task A_substitute_sees_only_what_waits_and_what_they_decided()
    {
        var stages = new[] { RouteOf.Stage((World.SignerA.Id, ParticipantRole.Acknowledge)), RouteOf.Stage((World.SignerS.Id, ParticipantRole.Approve)) };
        var before = await SendAsync(stages);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new GetDocumentQuery(before))).Failure());

        // Planned for tomorrow, it opens nothing today.
        var absence = await AbsentAsync(World.SignerA, World.SignerA2, 1, 3);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new GetDocumentQuery(before))).Failure());
        World.Clock.Now += TimeSpan.FromDays(1);
        var decided = (await GetAsync(World.SignerA2, before)).SubmittedAt!.Value;
        Assert.Contains((await World.As(World.SignerA2).SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Involved })).Ok().Items, d => d.Id == before);
        var left = await SendAsync(stages);
        Assert.True((await World.As(World.SignerA2).SendAsync(new AcknowledgeDocumentCommand(before, decided))).IsSuccess);

        Assert.True((await World.As(World.SignerA).SendAsync(new EndAbsenceCommand(World.SignerA.Id, absence))).IsSuccess);

        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new GetDocumentQuery(left))).Failure());
        Assert.Equal(before, (await GetAsync(World.SignerA2, before)).Id);
    }

    [Fact]
    public async Task A_document_the_absent_person_only_took_part_in_stays_closed()
    {
        var id = await CreateAsync(signers: [World.SignerS, World.SignerA]);
        await AbsentAsync(World.SignerA, World.SignerA2);

        // The stage of the absent person has not opened: there is nothing for the substitute to do yet.
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new GetDocumentQuery(id))).Failure());
        (await SignAsync(World.SignerS, id)).Ok();
        Assert.Equal(id, (await GetAsync(World.SignerA2, id)).Id);
    }

    private async Task<Guid> AbsentAsync(User member, User substitute, int from = 0, int to = 3)
        => (await World.As(member).SendAsync(new RecordAbsenceCommand(member.Id, substitute.Id, Today.AddDays(from), Today.AddDays(to), null))).Ok();

    private async Task<Guid> SendAsync(params RouteStage[] stages)
        => (await World.As(World.AuthorA).SendAsync(new CreateDocumentCommand("Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, stages, Cades, true, Upload()))).Ok();

    private List<(Guid UserId, NotificationKind Kind)> Told() => [.. World.NotificationEvents.Received.Select(static r => (r.UserId, r.Notification.Kind))];
}
