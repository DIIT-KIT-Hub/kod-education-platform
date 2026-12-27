using System.Text.Json;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;
using ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;
using ODC.Modules.Documents.Documents.Reassignment.Queries.SearchReassignmentPeople;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The replacement of an executor on every route that still waits for them.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class ReassignmentTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_person_is_replaced_where_they_are_awaited_and_what_they_decided_stays()
    {
        var waiting = await CreateAsync(signers: [World.SignerA, World.SignerS]);
        var later = await CreateAsync(signers: [World.SignerS, World.SignerA]);
        var decided = await CreateAsync(signers: [World.SignerA, World.SignerS]);
        (await SignAsync(World.SignerA, decided)).Ok();
        var draft = await CreateAsync(submit: false, signers: [World.SignerA]);
        var registrar = World.As(World.RegistrarA);

        var preview = (await registrar.SendAsync(Preview(World.SignerA.Id, World.SignerA2.Id))).Ok();
        Assert.Equal(new HashSet<Guid> { waiting, later }, preview.Items.Select(static d => d.Id).ToHashSet());
        Assert.All(preview.Items, static d => Assert.Null(d.Obstacle));
        Assert.Equal(new ReassignmentResultDto(2, 0, 0), (await registrar.SendAsync(new ReassignDocumentsCommand(World.SignerA.Id, World.SignerA2.Id))).Ok());

        Assert.Equal([World.SignerA2.Id, World.SignerS.Id], (await GetAsync(World.AuthorA, waiting)).Participants().Select(static p => p.UserId));
        Assert.Equal([World.SignerS.Id, World.SignerA2.Id], (await GetAsync(World.AuthorA, later)).Participants().Select(static p => p.UserId));
        Assert.Equal([World.SignerA.Id, World.SignerS.Id], (await GetAsync(World.AuthorA, decided)).Participants().Select(static p => p.UserId));
        Assert.Equal(World.SignerA.Id, Assert.Single((await GetAsync(World.AuthorA, draft)).Participants()).UserId);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(new GetDocumentQuery(waiting))).Failure());
        Assert.Contains(World.NotificationEvents.Received, r => r.UserId == World.SignerA2.Id && r.Notification.Kind == NotificationKind.DocumentToSign);
        Assert.Equal(2, World.Audit.Actions().Count(static a => a == AuditActions.DocumentReassigned));
    }

    [Fact]
    public async Task The_history_names_who_was_replaced_by_whom()
    {
        var id = await CreateAsync(signers: [World.SignerA, World.SignerS]);
        Assert.Equal(new ReassignmentResultDto(1, 0, 0), (await World.As(World.RegistrarA).SendAsync(new ReassignDocumentsCommand(World.SignerA.Id, World.SignerA2.Id))).Ok());

        // The history reads the organization's trail, which these tests record apart: the entry as the audit writes it.
        var place = new AuditChange(
            nameof(DocumentSigner),
            "1",
            AuditChangeState.Modified,
            new Dictionary<string, string?> { [nameof(DocumentSigner.UserId)] = World.SignerA.Id.ToString() },
            new Dictionary<string, string?> { [nameof(DocumentSigner.UserId)] = World.SignerA2.Id.ToString() },
            [nameof(DocumentSigner.UserId)]);
        await using (var db = World.OpenContext())
        {
            var entry = new AuditEntry(World.Clock.Now, AuditActions.DocumentReassigned, World.RegistrarA.Id, null, nameof(Document), id.ToString(), null, null);
            db.AuditEntries.Add(entry);
            db.Entry(entry).Property(static e => e.Changes).CurrentValue = JsonSerializer.Serialize<List<AuditChange>>([place], AuditChange.Json);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var replaced = Assert.Single((await World.As(World.AuthorA).SendAsync(new GetDocumentHistoryQuery(id))).Ok().Events, static e => e.Type == DocumentHistoryEventType.Reassigned);
        Assert.Contains(World.SignerA.LastName, replaced.OnBehalfOf, StringComparison.Ordinal);
        Assert.Contains(World.SignerA2.LastName, replaced.ReplacedBy, StringComparison.Ordinal);
        Assert.Equal(World.RegistrarA.Id, replaced.Actor?.Id);
    }

    [Fact]
    public async Task Documents_the_other_person_cannot_take_over_are_named_and_left()
    {
        await CreateAsync(signers: [World.SignerA, World.SignerA2]);
        var registrar = World.As(World.RegistrarA);

        Assert.Equal(ReassignmentObstacle.OnRoute, Assert.Single((await registrar.SendAsync(Preview(World.SignerA.Id, World.SignerA2.Id))).Ok().Items).Obstacle);
        Assert.Equal(ReassignmentObstacle.NoPermission, Assert.Single((await registrar.SendAsync(Preview(World.SignerA.Id, World.ReaderA.Id))).Ok().Items).Obstacle);
        Assert.Equal(new ReassignmentResultDto(0, 1, 0), (await registrar.SendAsync(new ReassignDocumentsCommand(World.SignerA.Id, World.ReaderA.Id))).Ok());
    }

    [Fact]
    public async Task The_preview_is_sorted_by_every_column_with_one_order_among_equal_rows()
    {
        var author = World.As(World.AuthorA);
        var free = (await author.SendAsync(Create([World.SignerA], submit: true, title: "Вимога"))).Ok();
        var shared = (await author.SendAsync(Create([World.SignerA, World.SignerA2], submit: true, title: "Акт"))).Ok();
        var approval = (await author.SendAsync(Create([], submit: true, title: "Баланс") with
        {
            Stages = [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve)) with { DaysLimit = 2 }],
        })).Ok();
        Guid[] signing = [.. new[] { free, shared }.Order()];
        Guid[] possible = [.. new[] { free, approval }.Order()];

        Assert.Equal([shared, approval, free], await OrderAsync("document", descending: false));
        Assert.Equal([free, approval, shared], await OrderAsync("document", descending: true));
        Assert.Equal([.. signing, approval], await OrderAsync("role", descending: false));
        Assert.Equal([approval, .. signing], await OrderAsync("role", descending: true));

        // Those without a deadline come last both ways.
        Assert.Equal([approval, .. signing], await OrderAsync("due", descending: false));
        Assert.Equal([approval, .. signing], await OrderAsync("due", descending: true));
        Assert.Equal([.. possible, shared], await OrderAsync("obstacle", descending: false));
        Assert.Equal([shared, .. possible], await OrderAsync("obstacle", descending: true));
    }

    [Fact]
    public async Task Only_documents_of_the_managers_organization_change()
    {
        var foreign = (await World.As(World.SignerB).SendAsync(new CreateDocumentCommand(
            "Лист",
            null,
            BuiltInDocumentTypes.Order,
            World.World.BProj.Id,
            RouteOf.Sequence(World.SignerA.Id),
            Cades,
            true,
            Upload()))).Ok();
        var registrar = World.As(World.RegistrarA);

        Assert.Equal(ErrorType.Forbidden, (await World.As(World.AuthorA).SendAsync(new ReassignDocumentsCommand(World.SignerA.Id, World.SignerA2.Id))).Failure());
        Assert.Equal(new ReassignmentResultDto(0, 0, 0), (await registrar.SendAsync(new ReassignDocumentsCommand(World.SignerA.Id, World.SignerA2.Id))).Ok());
        Assert.Equal(World.SignerA.Id, Assert.Single((await GetAsync(World.SignerB, foreign)).Participants()).UserId);
        Assert.Empty(await registrar.SendAsync(new SearchReassignmentPeopleQuery("Бондар", true)));
        Assert.Equal(ErrorType.NotFound, (await registrar.SendAsync(Preview(Guid.NewGuid(), World.SignerA2.Id))).Failure());
        Assert.Equal(ErrorType.Validation, (await registrar.SendAsync(Preview(World.SignerA.Id, World.SignerA.Id))).Failure());
    }

    private static PreviewReassignmentQuery Preview(Guid from, Guid to) => new() { FromId = from, ToId = to };

    private async Task<List<Guid>> OrderAsync(string sortBy, bool descending)
        => [.. (await World.As(World.RegistrarA).SendAsync(Preview(World.SignerA.Id, World.SignerA2.Id) with { SortBy = sortBy, Descending = descending })).Ok().Items.Select(static d => d.Id)];
}
