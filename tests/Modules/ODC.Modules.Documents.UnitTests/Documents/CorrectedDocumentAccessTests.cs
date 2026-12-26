using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Review R2-C02: while the author corrects a document that came back, whoever sees it only as its signer keeps seeing
/// what they were sent — on the card, in the register and in the file — until it is sent again.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class CorrectedDocumentAccessTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The title every document is created with.
    /// </summary>
    private const string SentTitle = "Наказ про відпустки";

    /// <summary>
    /// The title the author gives while correcting (after every other one in the alphabet).
    /// </summary>
    private const string NewTitle = "Ярлик таємний";

    /// <summary>
    /// The content every document is created with.
    /// </summary>
    private const string SentText = "%PDF-1.4 document";

    /// <summary>
    /// The content of the corrected file.
    /// </summary>
    private const string NewText = "%PDF-1.4 corrected";

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_signer_of_a_refused_document_is_not_shown_the_correction_before_it_is_sent()
    {
        var id = await CreateAsync(submit: true);
        await RefuseAsync(World.SignerA, id);
        await CorrectAsync(id, submit: false, World.SignerA);

        var card = await GetAsync(World.SignerA, id);
        Assert.Equal((SentTitle, "Опис", BuiltInDocumentTypes.Order, DocumentStatus.Rejected), (card.Title, card.Description, card.Type.Id, card.Status));
        Assert.Equal(("order.pdf", SentText.Length), (card.File.FileName, (int)card.File.Size));
        Assert.Equal([World.SignerA.Id, World.SignerA2.Id], card.Participants().Select(static s => s.UserId));
        Assert.Equal((SignerStatus.Rejected, "Невірні дати"), (card.Participants()[0].Status, card.Participants()[0].Comment));
        Assert.Empty(card.Refusals);
        Assert.Equal(SentText, await ReadAsync(World.SignerA, id));

        // The author and whoever reads the documents of the organization, drafts too, see the correction.
        foreach (var reader in new[] { World.AuthorA, World.RegistrarA })
        {
            var current = await GetAsync(reader, id);
            Assert.Equal((NewTitle, BuiltInDocumentTypes.Memo, "corrected.pdf"), (current.Title, current.Type.Id, current.File.FileName));
            Assert.Equal("Невірні дати", Assert.Single(current.Refusals).Reason);
            Assert.Equal(NewText, await ReadAsync(reader, id));
        }

        await SetStatusAsync(id, DocumentStatus.InSigning);
        Assert.Equal((NewTitle, "corrected.pdf"), ((await GetAsync(World.SignerA, id)).Title, (await GetAsync(World.SignerA, id)).File.FileName));
        Assert.Equal(NewText, await ReadAsync(World.SignerA, id));
    }

    [Fact]
    public async Task The_register_finds_sorts_and_shows_a_document_being_corrected_by_what_the_signer_was_sent()
    {
        var id = await CreateAsync(submit: true);
        var other = (await World.As(World.AuthorA).SendAsync(Create([World.SignerA], submit: true, title: "Оголошення"))).Ok();
        await RefuseAsync(World.SignerA, id);
        await CorrectAsync(id, submit: false, World.SignerA);

        var row = Assert.Single(await ListAsync(World.SignerA, new ListDocumentsQuery { Search = "відпустки" }));
        Assert.Equal((id, SentTitle, BuiltInDocumentTypes.Order, 2), (row.Id, row.Title, row.Type.Id, row.SignersCount));
        Assert.Empty(await ListAsync(World.SignerA, new ListDocumentsQuery { Search = "таємний" }));
        Assert.Empty(await ListAsync(World.SignerA, new ListDocumentsQuery { TypeId = BuiltInDocumentTypes.Memo }));
        Assert.Equal(new[] { id, other }.Order(), (await ListAsync(World.SignerA, new ListDocumentsQuery { TypeId = BuiltInDocumentTypes.Order })).Select(static d => d.Id).Order());
        Assert.Equal([id, other], (await ListAsync(World.SignerA, new ListDocumentsQuery { SortBy = "title" })).Select(static d => d.Id));

        // The author, the registrar (by the organization) and the viewer of every document find the correction.
        foreach (var reader in new[] { World.AuthorA, World.RegistrarA, World.AuditorB })
        {
            var current = Assert.Single(await ListAsync(reader, new ListDocumentsQuery { Search = "таємний" }));
            Assert.Equal((id, NewTitle, BuiltInDocumentTypes.Memo, 1), (current.Id, current.Title, current.Type.Id, current.SignersCount));
            Assert.Empty(await ListAsync(reader, new ListDocumentsQuery { Search = "відпустки" }));
            Assert.Equal(id, Assert.Single(await ListAsync(reader, new ListDocumentsQuery { TypeId = BuiltInDocumentTypes.Memo })).Id);
            Assert.Equal([other, id], (await ListAsync(reader, new ListDocumentsQuery { SortBy = "title" })).Select(static d => d.Id));
        }
    }

    [Fact]
    public async Task Whoever_signed_a_parallel_route_another_person_refused_sees_the_version_they_signed()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        (await SignAsync(World.SignerA, id)).Ok();
        await RefuseAsync(World.SignerA2, id);
        await CorrectAsync(id, submit: false, World.SignerA, World.SignerA2);

        foreach (var signer in new[] { World.SignerA, World.SignerA2 })
        {
            var card = await GetAsync(signer, id);
            Assert.Equal((SentTitle, "order.pdf"), (card.Title, card.File.FileName));
            Assert.Equal([SignerStatus.Signed, SignerStatus.Rejected], card.Participants().Select(static s => s.Status));
            Assert.Equal(SentText, await ReadAsync(signer, id));
            var annulled = Assert.Single(card.AnnulledSignatures);
            Assert.Equal(World.SignerA.Id, annulled.UserId);
            Assert.Equal(SentText, await ReadAsync((await World.As(signer).SendAsync(new GetAnnulledSignatureFileQuery(id, annulled.Id, SignedVersion: true))).Ok()));
        }

        // Sent again, everyone reads the new file; the signed one stays with the annulled signature.
        await SetStatusAsync(id, DocumentStatus.InSigning);
        Assert.Equal(NewText, await ReadAsync(World.SignerA, id));
        Assert.Empty(World.Files.Deleted);
    }

    [Fact]
    public async Task A_guest_on_the_route_is_not_shown_the_correction()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        await RefuseAsync(World.SignerA, id);
        await CorrectAsync(id, submit: false, World.SignerA);

        var guest = World.As(World.SignerA, permissions: OrganizationPermissions.Participant, access: OrganizationAccess.Guest);

        Assert.Equal(SentTitle, (await guest.SendAsync(new GetDocumentQuery(id))).Ok().Title);
        Assert.Equal(SentTitle, Assert.Single((await guest.SendAsync(new ListDocumentsQuery())).Ok().Items).Title);
        Assert.Empty((await guest.SendAsync(new ListDocumentsQuery { Search = "таємний" })).Ok().Items);
        Assert.Equal(SentText, await ReadAsync((await guest.SendAsync(new GetDocumentFileQuery(id))).Ok()));
    }

    [Fact]
    public async Task A_withdrawn_document_with_an_annulled_signature_shows_its_signer_the_version_sent_last()
    {
        var id = await CreateAsync(submit: true);
        (await SignAsync(World.SignerA, id)).Ok();
        await RefuseAsync(World.SignerA2, id);
        await CorrectAsync(id, submit: true, World.SignerA, World.SignerA2);
        await SetStatusAsync(id, DocumentStatus.Draft);

        World.Clock.Now += TimeSpan.FromMinutes(1);
        await SaveAsync(id, submit: false, "Третя редакція", Upload("third.pdf", "%PDF-1.4 third"), World.SignerA, World.SignerA2);

        var card = await GetAsync(World.SignerA, id);
        Assert.Equal((DocumentStatus.Draft, NewTitle, "corrected.pdf"), (card.Status, card.Title, card.File.FileName));
        Assert.Equal(NewText, await ReadAsync(World.SignerA, id));
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new GetDocumentQuery(id))).Failure());
    }

    [Fact]
    public async Task A_person_taken_off_and_put_on_the_route_again_waits_until_it_is_sent_whatever_they_signed_before()
    {
        var id = await CreateAsync(submit: true);
        (await SignAsync(World.SignerA, id)).Ok();
        await RefuseAsync(World.SignerA2, id);
        await CorrectAsync(id, submit: false, World.SignerA2);
        World.Clock.Now += TimeSpan.FromMinutes(1);
        await SaveAsync(id, submit: false, NewTitle, file: null, World.SignerA, World.SignerA2);

        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(new GetDocumentQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(new GetDocumentFileQuery(id))).Failure());

        World.Clock.Now += TimeSpan.FromMinutes(1);
        await SetStatusAsync(id, DocumentStatus.InSigning);
        Assert.Equal(NewText, await ReadAsync(World.SignerA, id));
        Assert.Single((await GetAsync(World.SignerA, id)).AnnulledSignatures);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_sent_file_is_kept_while_it_is_shown_and_deleted_when_the_document_is_sent_again(bool fromTheForm)
    {
        var id = await CreateAsync(submit: true);
        var original = Assert.Single(World.Files.In("documents"));
        await RefuseAsync(World.SignerA, id);
        await CorrectAsync(id, submit: false, World.SignerA);
        Assert.Empty(World.Files.Deleted);

        // A draft of the correction nobody was sent goes as soon as it is replaced.
        var draft = Assert.Single(World.Files.In("documents"), key => key != original);
        await CorrectAsync(id, submit: false, World.SignerA);
        Assert.Equal([draft], World.Files.Deleted);

        if (fromTheForm)
        {
            await SaveAsync(id, submit: true, NewTitle, file: null, World.SignerA);
        }
        else
        {
            await SetStatusAsync(id, DocumentStatus.InSigning);
        }

        Assert.Equal([draft, original], World.Files.Deleted);
        Assert.Equal(NewText, await ReadAsync(World.SignerA, id));
        Assert.False(World.Db.Set<SentVersion>().Any());
    }

    [Fact]
    public async Task Deleting_a_document_being_corrected_deletes_both_files()
    {
        var id = await CreateAsync(submit: true);
        await RefuseAsync(World.SignerA, id);
        await CorrectAsync(id, submit: false, World.SignerA);
        Assert.Equal(2, World.Files.In("documents").Count);

        Assert.True((await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);

        Assert.Empty(World.Files.In("documents"));
        Assert.False(World.Db.Set<SentVersion>().Any());
    }

    [Fact]
    public async Task An_archived_correction_still_shows_its_signer_what_they_were_sent()
    {
        var id = await CreateAsync(submit: true);
        await RefuseAsync(World.SignerA, id);
        await CorrectAsync(id, submit: false, World.SignerA);

        await SetStatusAsync(id, DocumentStatus.Archived);

        Assert.Equal((DocumentStatus.Archived, SentTitle), ((await GetAsync(World.SignerA, id)).Status, (await GetAsync(World.SignerA, id)).Title));
        Assert.Equal(SentTitle, Assert.Single(await ListAsync(World.SignerA, new ListDocumentsQuery { Scope = DocumentScope.Archive })).Title);
        Assert.Equal(SentText, await ReadAsync(World.SignerA, id));
    }

    [Fact]
    public async Task The_sent_file_counts_in_the_quota_of_its_author()
    {
        World.StorageQuotas.DocumentsPersonMegabytes = 1;
        var author = World.As(World.AuthorA);
        var id = (await author.SendAsync(Create([World.SignerA], submit: true, file: Large()))).Ok();
        await RefuseAsync(World.SignerA, id);
        await SaveAsync(id, submit: false, NewTitle, Large(), World.SignerA);

        var refused = await author.SendAsync(Create([World.SignerA], file: Large()));
        Assert.Equal(StorageQuota.ErrorCode, refused.Error?.Code);

        await SetStatusAsync(id, DocumentStatus.InSigning);
        Assert.True((await author.SendAsync(Create([World.SignerA], file: Large()))).IsSuccess);
    }

    /// <summary>
    /// A file of which a quota of one megabyte holds two and not three.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Large() => Upload("large.pdf", "%PDF-1.4 " + new string('x', 400_000));

    /// <summary>
    /// Reads a downloaded file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>Its text.</returns>
    private static async Task<string> ReadAsync(DownloadableFile file)
    {
        using var reader = new StreamReader(file.Content);
        return await reader.ReadToEndAsync(Token);
    }

    /// <summary>
    /// Downloads the document's file as a person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="id">The document.</param>
    /// <returns>Its text.</returns>
    private async Task<string> ReadAsync(User user, Guid id) => await ReadAsync((await World.As(user).SendAsync(new GetDocumentFileQuery(id))).Ok());

    /// <summary>
    /// Reads the register as a person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="query">The filters.</param>
    /// <returns>The rows.</returns>
    private async Task<IReadOnlyList<DocumentListItemDto>> ListAsync(User user, ListDocumentsQuery query) => (await World.As(user).SendAsync(query)).Ok().Items;

    /// <summary>
    /// Refuses to sign a document; a minute passes.
    /// </summary>
    /// <param name="signer">Who refuses.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task RefuseAsync(User signer, Guid id)
    {
        Assert.True((await World.As(signer).SendAsync(new RejectDocumentCommand(id, "Невірні дати"))).IsSuccess);
        World.Clock.Now += TimeSpan.FromMinutes(1);
    }

    /// <summary>
    /// Saves the correction of the author: another title, kind, route and file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="submit">Whether to send it at once.</param>
    /// <param name="signers">The route.</param>
    /// <returns>A task.</returns>
    private Task CorrectAsync(Guid id, bool submit, params User[] signers)
        => SaveAsync(id, submit, NewTitle, Upload("corrected.pdf", NewText), signers);

    /// <summary>
    /// Saves a document as its author, which succeeds.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="submit">Whether to send it at once.</param>
    /// <param name="title">The title.</param>
    /// <param name="file">The new file, or <see langword="null"/> to keep it.</param>
    /// <param name="signers">The route.</param>
    /// <returns>A task.</returns>
    private async Task SaveAsync(Guid id, bool submit, string title, FileUpload? file, params User[] signers)
    {
        var saved = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), title, null, BuiltInDocumentTypes.Memo, World.World.AHr.Id, RouteOf.Parallel([.. signers.Select(static s => s.Id)]), Cades, submit, file));
        Assert.True(saved.IsSuccess, saved.Error?.Message);
    }

    /// <summary>
    /// Changes the state of a document as its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="status">The state.</param>
    /// <returns>A task.</returns>
    private async Task SetStatusAsync(Guid id, DocumentStatus status)
        => Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, status))).IsSuccess);
}
