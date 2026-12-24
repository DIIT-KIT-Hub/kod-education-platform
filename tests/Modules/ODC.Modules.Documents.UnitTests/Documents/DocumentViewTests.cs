using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Views.Commands.RecordDocumentView;
using ODC.Modules.Documents.Documents.Views.Persistence;
using ODC.Modules.Documents.Documents.Views.Queries.ListDocumentViews;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Who opened a document and took its files: counted for each person, told to its author and managers alone.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentViewTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Every_opening_is_counted_in_one_row_and_the_first_moment_stays()
    {
        var id = await RegisterAsync();
        await OpenAsync(World.SignerA, id);
        var first = World.Clock.Now;
        Pass(TimeSpan.FromHours(2));
        await OpenAsync(World.SignerA, id);
        await OpenAsync(World.AuthorA, id);

        var views = (await Member(World.AuthorA).SendAsync(new ListDocumentViewsQuery(id))).Ok();

        // The author's own opening is not counted.
        var view = Assert.Single(views.People);
        Assert.Equal((World.SignerA.Id, first, World.Clock.Now, 2, 0), (view.Person.Id, view.FirstViewedAt!.Value, view.LastViewedAt!.Value, view.ViewCount, view.DownloadCount));
        Assert.Equal(1, views.TotalCount);
        Assert.Equal([World.SignerA2.Id], views.NotOpened.Select(static p => p.Id));
    }

    [Fact]
    public async Task Only_the_author_and_the_managers_are_told_who_opened_it()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerB);

        Assert.True((await Member(World.AuthorA).SendAsync(new ListDocumentViewsQuery(id))).IsSuccess);
        Assert.True((await Member(World.RegistrarA).SendAsync(new ListDocumentViewsQuery(id))).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerA).SendAsync(new ListDocumentViewsQuery(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.UnitViewerHr).SendAsync(new ListDocumentViewsQuery(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new ListDocumentViewsQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new ListDocumentViewsQuery(id))).Failure());
    }

    [Fact]
    public async Task An_opening_of_a_document_the_person_does_not_see_is_no_opening()
    {
        var draft = await RegisterAsync(submit: false);

        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new RecordDocumentViewCommand(draft))).Failure());

        // Nobody is said to have left a draft unopened: it was sent to nobody.
        var views = (await Member(World.AuthorA).SendAsync(new ListDocumentViewsQuery(draft))).Ok();
        Assert.Empty(views.People);
        Assert.Empty(views.NotOpened);
    }

    [Fact]
    public async Task A_download_is_counted_and_audited_once_an_hour_for_each_file()
    {
        var id = await RegisterAsync();
        await DownloadAsync(World.SignerA, id);

        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.DocumentDownloaded);
        Assert.Equal((nameof(Document), id.ToString()), (entry.EntityType, entry.EntityId));

        // The world keeps its entries beside the database: this is the one the first download wrote.
        await using (var db = World.OpenContext())
        {
            db.AuditEntries.Add(new AuditEntry(World.Clock.Now, entry.Action, World.SignerA.Id, null, entry.EntityType, entry.EntityId, entry.Details, null));
            await db.SaveChangesAsync(Token);
        }

        Pass(TimeSpan.FromMinutes(30));
        await DownloadAsync(World.SignerA, id);
        Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.DocumentDownloaded);
        await DownloadAsync(World.SignerA2, id);
        Assert.Equal(2, World.Audit.Entries.Count(static e => e.Action == AuditActions.DocumentDownloaded));
        Pass(TimeSpan.FromMinutes(31));
        await DownloadAsync(World.SignerA, id);
        Assert.Equal(3, World.Audit.Entries.Count(static e => e.Action == AuditActions.DocumentDownloaded));

        // Taking the file is not opening the card.
        var views = (await Member(World.AuthorA).SendAsync(new ListDocumentViewsQuery(id))).Ok();
        var taken = views.People.Single(p => p.Person.Id == World.SignerA.Id);
        Assert.Equal((0, 3), (taken.ViewCount, taken.DownloadCount));
        Assert.Null(taken.FirstViewedAt);
        Assert.Contains(views.NotOpened, p => p.Id == World.SignerA.Id);
    }

    [Fact]
    public async Task The_author_s_download_is_audited_and_not_counted()
    {
        var id = await RegisterAsync();
        await DownloadAsync(World.AuthorA, id);

        Assert.Contains(AuditActions.DocumentDownloaded, World.Audit.Actions());
        Assert.False(await Dated.DocumentViews.AnyAsync(Token));
    }

    /// <summary>
    /// Opens the card of a document.
    /// </summary>
    /// <param name="user">Who opens it.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task OpenAsync(User user, Guid id) => Assert.True((await Member(user).SendAsync(new RecordDocumentViewCommand(id))).IsSuccess);

    /// <summary>
    /// Downloads the file of a document.
    /// </summary>
    /// <param name="user">Who downloads it.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task DownloadAsync(User user, Guid id)
    {
        var file = (await Member(user).SendAsync(new GetDocumentFileQuery(id))).Ok();
        await file.Content.DisposeAsync();
    }
}
