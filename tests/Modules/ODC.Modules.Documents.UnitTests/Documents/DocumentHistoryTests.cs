using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.History.Services;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The history of a document: what the trail and the document itself tell of it, and how much of it a participant reads.
/// The world records audit entries beside the database, so the tests write those the history reads themselves.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentHistoryTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_whole_history_tells_the_sending_the_refusal_and_the_signatures_the_newest_first()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        Pass(TimeSpan.FromHours(1));
        await RefuseAsync(id, World.SignerA);
        Pass(TimeSpan.FromHours(1));
        await CorrectAsync(id, "Виправлений наказ", submit: true, World.SignerA);
        Pass(TimeSpan.FromHours(1));
        (await SignAsync(World.SignerA, id)).Ok();

        var history = await ReadAsync(World.AuthorA, id);

        Assert.True(history.IsWhole);
        Assert.False(history.IsTruncated);
        Assert.Equal(
            [DocumentHistoryEventType.Completed, DocumentHistoryEventType.Signed, DocumentHistoryEventType.Sent, DocumentHistoryEventType.Refused, DocumentHistoryEventType.Created],
            history.Events.Select(static e => e.Type));
        Assert.Equal(World.SignerA.Id, history.Events[1].Actor?.Id);
        Assert.Equal(World.AuthorA.Id, history.Events[^1].Actor?.Id);
        Assert.Null(history.Events[0].Actor);
    }

    [Fact]
    public async Task The_entries_of_the_trail_are_told_as_events_and_unknown_ones_are_not()
    {
        var id = await RegisterAsync(submit: false);
        Pass(TimeSpan.FromHours(1));
        await RecordAsync(id, AuditActions.DocumentUpdated, Changed(nameof(Document), nameof(Document.Title)));
        Pass(TimeSpan.FromHours(1));
        await RecordAsync(id, AuditActions.DocumentArchived);
        Pass(TimeSpan.FromHours(1));
        await RecordAsync(id, AuditActions.DocumentRestored);
        await RecordAsync(id, AuditActions.DocumentDownloaded);
        await RecordAsync(Guid.NewGuid(), AuditActions.DocumentArchived);

        var history = await ReadAsync(World.AuthorA, id);

        Assert.Equal(
            [DocumentHistoryEventType.Restored, DocumentHistoryEventType.Archived, DocumentHistoryEventType.DetailsChanged, DocumentHistoryEventType.Created],
            history.Events.Select(static e => e.Type));
    }

    [Fact]
    public async Task A_document_is_created_before_anything_else_of_its_request()
    {
        // The request that creates and sends a document reads the clock several times: the entry of the sending may stand
        // some microseconds before the moment the document keeps of its creation.
        var id = await RegisterAsync(submit: false);
        await RecordAsync(id, AuditActions.DocumentSubmitted, at: World.Clock.Now.AddTicks(-350));

        var history = await ReadAsync(World.AuthorA, id);

        Assert.Equal([DocumentHistoryEventType.Sent, DocumentHistoryEventType.Created], history.Events.Select(static e => e.Type));
        Assert.Equal(history.Events[0].Moment, history.Events[1].Moment);
    }

    [Fact]
    public async Task A_participant_reads_only_what_concerns_the_route_since_they_were_put_on_it()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        Pass(TimeSpan.FromHours(1));
        await RefuseAsync(id, World.SignerA);
        Pass(TimeSpan.FromHours(1));
        await CorrectAsync(id, "Виправлений наказ", submit: true, World.SignerA, World.SignerA2);
        await RecordAsync(id, AuditActions.DocumentUpdated, Changed(nameof(Document), nameof(Document.Title)));

        var first = await ReadAsync(World.SignerA, id);
        Assert.False(first.IsWhole);
        Assert.Equal([DocumentHistoryEventType.Sent, DocumentHistoryEventType.Refused], first.Events.Select(static e => e.Type));

        // The second signer was not on the route yet when the first one refused.
        var second = await ReadAsync(World.SignerA2, id);
        Assert.Equal([DocumentHistoryEventType.Sent], second.Events.Select(static e => e.Type));
    }

    [Fact]
    public async Task The_resolutions_are_told_to_whoever_works_here_and_never_to_a_guest()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        Pass(TimeSpan.FromHours(1));
        await RecordAsync(id, AuditActions.ResolutionCreated);
        Pass(TimeSpan.FromHours(1));
        await RecordAsync(id, AuditActions.ResolutionAccepted);

        Assert.Equal(
            [DocumentHistoryEventType.ResolutionAccepted, DocumentHistoryEventType.ResolutionCreated],
            (await ReadAsync(World.AuthorA, id)).Events.Take(2).Select(static e => e.Type));
        Assert.Equal(3, (await ReadAsync(World.SignerA, id)).Events.Count);
        var guest = (await Guest(World.SignerA).SendAsync(new GetDocumentHistoryQuery(id))).Ok();
        Assert.Equal([DocumentHistoryEventType.Sent], guest.Events.Select(static e => e.Type));
    }

    [Fact]
    public async Task Whoever_does_not_see_the_document_finds_no_history()
    {
        var draft = await RegisterAsync(submit: false, World.SignerA, World.SignerB);

        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new GetDocumentHistoryQuery(draft))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetDocumentHistoryQuery(draft))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerB).SendAsync(new GetDocumentHistoryQuery(draft))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new GetDocumentHistoryQuery(Guid.NewGuid()))).Failure());
    }

    [Fact]
    public void A_change_is_told_by_what_it_changed()
    {
        Assert.Equal([DocumentHistoryEventType.FileReplaced], HistoryTimeline.Classify(Changed(nameof(Document), "File.Sha256")));
        Assert.Equal([DocumentHistoryEventType.RouteChanged], HistoryTimeline.Classify(Changed(nameof(DocumentSigner), nameof(DocumentSigner.Order))));
        Assert.Equal(
            [DocumentHistoryEventType.FileReplaced, DocumentHistoryEventType.DetailsChanged],
            HistoryTimeline.Classify(Changed(nameof(Document), "File.Sha256", nameof(Document.Title))));
        Assert.Equal([DocumentHistoryEventType.RouteChanged], HistoryTimeline.Classify(Changed(nameof(DocumentSigner), nameof(DocumentSigner.Stage))));

        // A record that cannot be read still tells that something changed.
        Assert.Equal([DocumentHistoryEventType.DetailsChanged], HistoryTimeline.Classify("{"));
        Assert.Empty(HistoryTimeline.Classify(null));
    }

    /// <summary>
    /// The record of one changed entity, as the audit writes it.
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="properties">Its changed properties.</param>
    /// <returns>The record.</returns>
    private static string Changed(string entity, params string[] properties)
        => JsonSerializer.Serialize<List<AuditChange>>([new AuditChange(entity, "1", AuditChangeState.Modified, null, null, properties)], AuditChange.Json);

    /// <summary>
    /// Writes an entry about a document into the organization's trail, by its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="action">The action.</param>
    /// <param name="changes">The record of changes.</param>
    /// <param name="at">When it happened; now without one.</param>
    /// <returns>A task.</returns>
    private async Task RecordAsync(Guid id, string action, string? changes = null, DateTimeOffset? at = null)
    {
        await using var db = World.OpenContext();
        var entry = new AuditEntry(at ?? World.Clock.Now, action, World.AuthorA.Id, null, nameof(Document), id.ToString(), null, null);
        db.AuditEntries.Add(entry);
        db.Entry(entry).Property(static e => e.Changes).CurrentValue = changes;
        await db.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Reads the history as a person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="id">The document.</param>
    /// <returns>The history.</returns>
    private async Task<DocumentHistoryDto> ReadAsync(User user, Guid id) => (await Member(user).SendAsync(new GetDocumentHistoryQuery(id))).Ok();
}
