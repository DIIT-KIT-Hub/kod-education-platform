using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.RestoreDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Creating, changing, sending, withdrawing, archiving and deleting documents.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class DocumentLifecycleTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_draft_gets_a_number_stores_the_file_with_its_digest_and_tells_nobody()
    {
        var id = await CreateAsync(submit: false);

        var document = await GetAsync(World.AuthorA, id);
        Assert.Equal("2026/000001", document.RegistrationNumber);
        Assert.Equal(DocumentStatus.Draft, document.Status);
        Assert.Equal("order.pdf", document.File.FileName);
        Assert.True(document.File.IsPdf);
        Assert.Equal(64, document.File.Sha256.Length);
        Assert.Single(World.Files.In("documents"));
        Assert.Equal([World.SignerA.Id, World.SignerA2.Id], document.Participants().Select(static s => s.UserId));
        Assert.Contains(AuditActions.DocumentCreated, World.Audit.Actions());
        Assert.Empty(World.NotificationEvents.Received);

        Assert.True(document.Actions.CanEdit);
        Assert.True(document.Actions.CanSubmit);
        Assert.True(document.Actions.CanDelete);
        Assert.False(document.Actions.CanWithdraw);
        Assert.False(document.Actions.CanSign);
    }

    [Fact]
    public async Task A_document_sent_at_once_tells_the_first_signer_of_a_sequential_route_only()
    {
        var id = await CreateAsync(submit: true);

        Assert.Equal(DocumentStatus.InSigning, (await GetAsync(World.AuthorA, id)).Status);
        var told = Assert.Single(World.NotificationEvents.Received);
        Assert.Equal(World.SignerA.Id, told.UserId);
        Assert.Equal(NotificationKind.DocumentToSign, told.Notification.Kind);
    }

    [Fact]
    public async Task A_parallel_route_tells_every_signer_at_once()
    {
        await CreateAsync(submit: true, parallel: true);

        Assert.Equal(
            new[] { World.SignerA.Id, World.SignerA2.Id }.Order(),
            World.NotificationEvents.Received.Where(static r => r.Notification.Kind == NotificationKind.DocumentToSign).Select(static r => r.UserId).Order());
    }

    [Theory]
    [InlineData("run.exe")]
    [InlineData("noextension")]
    public async Task An_unsupported_file_type_is_refused_before_anything_is_stored(string name)
    {
        var result = await World.As(World.AuthorA).SendAsync(Create([World.SignerA], file: Upload(name)));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Empty(World.Files.Stored);
    }

    [Fact]
    public async Task A_file_over_25_megabytes_is_refused()
    {
        var result = await World.As(World.AuthorA).SendAsync(Create([World.SignerA], file: Upload(length: (25L * 1024 * 1024) + 1)));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Empty(World.Files.Stored);
    }

    [Fact]
    public async Task The_author_registers_documents_only_in_units_of_their_positions()
    {
        var result = await World.As(World.AuthorA).SendAsync(Create([World.SignerA], unit: World.World.BProj.Id));

        Assert.Equal(ErrorType.Validation, result.Failure());
    }

    [Fact]
    public async Task Signers_must_be_existing_active_users()
    {
        World.SignerA2.SetActive(false);
        World.World.Master.SaveChanges();

        var inactive = await World.As(World.AuthorA).SendAsync(Create([World.SignerA, World.SignerA2]));
        var unknown = await World.As(World.AuthorA).SendAsync(new CreateDocumentCommand("Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(Guid.NewGuid()), Cades, false, Upload()));

        Assert.Equal(ErrorType.Validation, inactive.Failure());
        Assert.Equal(ErrorType.Validation, unknown.Failure());
    }

    [Fact]
    public async Task A_rule_of_the_domain_refuses_the_document_and_the_stored_file_is_removed()
    {
        var noTitle = await World.As(World.AuthorA).SendAsync(Create([World.SignerA], title: "  "));
        var noSigners = await World.As(World.AuthorA).SendAsync(Create([], submit: true));

        Assert.Equal(ErrorType.Validation, noTitle.Failure());
        Assert.Equal(ErrorType.Validation, noSigners.Failure());
        Assert.Empty(World.Files.Stored);
        Assert.Equal(2, World.Files.Deleted.Count);
        Assert.Empty(World.Db.Documents);
    }

    [Fact]
    public async Task A_broken_registration_number_is_a_validation_error_and_the_file_is_removed()
    {
        World.Numbers.IssueInvalid = true;

        var result = await World.As(World.AuthorA).SendAsync(Create([World.SignerA]));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Empty(World.Files.Stored);
    }

    [Fact]
    public async Task Only_users_allowed_to_create_documents_can_create_them()
    {
        var result = await World.As(World.ReaderA).SendAsync(Create([World.SignerA]));

        Assert.Equal(ErrorType.Forbidden, result.Failure());
        Assert.Empty(World.Files.Stored);
    }

    [Fact]
    public async Task The_author_changes_a_draft_replaces_its_file_and_the_old_file_is_removed()
    {
        var id = await CreateAsync(submit: false);
        var oldKey = World.Files.In("documents").Single();

        var result = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ (нова редакція)", "Нова редакція", BuiltInDocumentTypes.Memo, World.World.AHr.Id, RouteOf.Parallel(World.SignerA2.Id), Cades, false, Upload("order.docx", "PK\u0003\u0004new")));

        Assert.True(result.IsSuccess);
        var document = await GetAsync(World.AuthorA, id);
        Assert.Equal("Наказ (нова редакція)", document.Title);
        Assert.Equal(BuiltInDocumentTypes.Memo, document.Type.Id);
        Assert.Single(document.Stages);
        Assert.Equal("order.docx", document.File.FileName);
        Assert.False(document.File.IsPdf);
        Assert.Equal([World.SignerA2.Id], document.Participants().Select(static s => s.UserId));
        Assert.Contains(oldKey, World.Files.Deleted);
        Assert.Contains(AuditActions.DocumentUpdated, World.Audit.Actions());
    }

    [Fact]
    public async Task Changing_a_draft_without_a_file_keeps_the_file_and_can_send_it()
    {
        var id = await CreateAsync(submit: false);

        var result = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, true, null));

        Assert.True(result.IsSuccess);
        var document = await GetAsync(World.AuthorA, id);
        Assert.Equal(DocumentStatus.InSigning, document.Status);
        Assert.Equal("order.pdf", document.File.FileName);
        Assert.Contains(AuditActions.DocumentSubmitted, World.Audit.Actions());
        Assert.Contains(World.NotificationEvents.Received, r => r.UserId == World.SignerA.Id && r.Notification.Kind == NotificationKind.DocumentToSign);
    }

    [Fact]
    public async Task Sending_a_changed_draft_needs_a_signer()
    {
        var id = await CreateAsync(submit: false);

        var result = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, [], Cades, true, null));

        Assert.Equal(ErrorType.Validation, result.Failure());
    }

    [Fact]
    public async Task A_document_in_signing_cannot_be_changed_and_a_new_file_is_removed_again()
    {
        var id = await CreateAsync(submit: true);

        var result = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Інша назва", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, false, Upload("other.pdf", "%PDF-1.4 other")));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Single(World.Files.In("documents"));
        Assert.Equal("Наказ про відпустки", (await GetAsync(World.AuthorA, id)).Title);
    }

    [Fact]
    public async Task Only_the_author_changes_a_document_and_others_do_not_even_see_it()
    {
        var id = await CreateAsync(submit: false);
        var update = new UpdateDocumentCommand(id, await RevisionAsync(id), "Чужа правка", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, false, null);

        Assert.Equal(ErrorType.Forbidden, (await World.As(World.RegistrarA).SendAsync(update)).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(update)).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.AuthorA).SendAsync(update with { Id = Guid.NewGuid() })).Failure());
    }

    [Fact]
    public async Task A_change_made_from_an_earlier_revision_is_refused_and_overwrites_nothing()
    {
        var id = await CreateAsync(submit: false);
        var author = World.As(World.AuthorA);
        var opened = (await author.SendAsync(new GetDocumentForEditQuery(id))).Ok().Revision;
        UpdateDocumentCommand Change(int revision, string title, FileUpload? file = null) => new(
            id, revision, title, null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, false, file);

        Assert.True((await author.SendAsync(Change(opened, "Перше вікно"))).IsSuccess);
        var stale = await author.SendAsync(Change(opened, "Друге вікно", Upload("other.pdf", "%PDF-1.4 other")));

        Assert.Equal((ErrorType.Conflict, "concurrency"), (stale.Failure(), stale.Error?.Code));
        Assert.Single(World.Files.In("documents"));
        var now = (await author.SendAsync(new GetDocumentForEditQuery(id))).Ok();

        // One save makes exactly one new revision, so a form that saved the document goes on with the next number.
        Assert.Equal(("Перше вікно", opened + 1), (now.Title, now.Revision));
        Assert.True((await author.SendAsync(Change(opened + 1, "Друге вікно"))).IsSuccess);
        Assert.Equal("Друге вікно", (await GetAsync(World.AuthorA, id)).Title);
    }

    [Fact]
    public async Task What_the_author_was_not_shown_is_not_sent()
    {
        var id = await CreateAsync(submit: false);
        var author = World.As(World.AuthorA);
        var shown = await SendingAsync(id);
        Assert.True((await author.SendAsync(await DocumentChange.OfAsync(id, World, BuiltInDocumentTypes.Order))).IsSuccess);

        var stale = await author.SendAsync(shown);
        Assert.Equal((ErrorType.Conflict, "concurrency"), (stale.Failure(), stale.Error?.Code));
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(shown with { Revision = null })).Failure());
        Assert.Equal(DocumentStatus.Draft, (await GetAsync(World.AuthorA, id)).Status);

        // The same holds for a document that came back: withdrawn, changed in another window and sent again.
        var card = await GetAsync(World.AuthorA, id);
        Assert.True((await author.SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.InSigning, card.Revision))).IsSuccess);
        Assert.True((await author.SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);
        Assert.True((await author.SendAsync(await DocumentChange.OfAsync(id, World, BuiltInDocumentTypes.Order))).IsSuccess);
        Assert.Equal("concurrency", (await author.SendAsync(shown with { Revision = card.Revision })).Error?.Code);
    }

    [Fact]
    public async Task The_card_tells_the_revision_only_to_the_author_while_they_may_change_the_document()
    {
        var draft = await CreateAsync(submit: false);
        var sent = await CreateAsync(submit: true);

        Assert.Equal(1, (await GetAsync(World.AuthorA, draft)).Revision);
        Assert.Null((await GetAsync(World.RegistrarA, draft)).Revision);
        Assert.Null((await GetAsync(World.AuthorA, sent)).Revision);
        Assert.Null((await GetAsync(World.SignerA, sent)).Revision);
    }

    [Fact]
    public async Task A_changed_document_must_stay_in_a_unit_of_the_author()
    {
        var id = await CreateAsync(submit: false);

        var result = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ", null, BuiltInDocumentTypes.Order, World.World.BProj.Id, RouteOf.Sequence(World.SignerA.Id), Cades, false, null));

        Assert.Equal(ErrorType.Validation, result.Failure());
    }

    [Fact]
    public async Task The_edit_form_is_given_only_to_the_author_of_an_editable_document()
    {
        var id = await CreateAsync(submit: false);

        var model = (await World.As(World.AuthorA).SendAsync(new GetDocumentForEditQuery(id))).Ok();
        Assert.Equal([World.SignerA.Id, World.SignerA2.Id], model.Stages.Select(static s => Assert.Single(s.Participants).Person!.Id));
        Assert.Equal(World.World.AHr.Id, model.Unit.Id);

        Assert.Equal(ErrorType.Forbidden, (await World.As(World.RegistrarA).SendAsync(new GetDocumentForEditQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new GetDocumentForEditQuery(id))).Failure());

        await World.As(World.AuthorA).SendAsync(await SendingAsync(id));
        Assert.Equal(ErrorType.Conflict, (await World.As(World.AuthorA).SendAsync(new GetDocumentForEditQuery(id))).Failure());
    }

    [Fact]
    public async Task The_author_sends_and_withdraws_a_document_until_someone_signs_it()
    {
        var id = await CreateAsync(submit: false);
        var author = World.As(World.AuthorA);

        Assert.True((await author.SendAsync(await SendingAsync(id))).IsSuccess);
        Assert.True((await GetAsync(World.AuthorA, id)).Actions.CanWithdraw);
        Assert.True((await author.SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);
        Assert.Equal(DocumentStatus.Draft, (await GetAsync(World.AuthorA, id)).Status);
        Assert.Contains(AuditActions.DocumentWithdrawn, World.Audit.Actions());

        await author.SendAsync(await SendingAsync(id));
        (await SignAsync(World.SignerA, id)).Ok();
        Assert.False((await GetAsync(World.AuthorA, id)).Actions.CanWithdraw);
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).Failure());
    }

    [Fact]
    public async Task A_document_one_signer_declined_asks_the_others_no_more()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        Assert.Equal(1, await World.As(World.SignerA2).SendAsync(new CountUnreadNotificationsQuery()));

        Assert.True((await World.As(World.SignerA).SendAsync(new RejectDocumentCommand(id, "Невірні дати"))).IsSuccess);

        Assert.Equal(0, await World.As(World.SignerA2).SendAsync(new CountUnreadNotificationsQuery()));
        Assert.Contains(World.NotificationEvents.Changed, c => c.UserId == World.SignerA2.Id && c.UnreadCount == 0);
    }

    [Fact]
    public async Task A_withdrawn_document_asks_nobody_to_sign_any_more_and_a_deleted_one_leaves_no_notification()
    {
        var id = await CreateAsync(submit: true);
        var signer = World.As(World.SignerA);
        Assert.Equal(1, await signer.SendAsync(new CountUnreadNotificationsQuery()));

        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);

        Assert.Equal(0, await World.As(World.SignerA).SendAsync(new CountUnreadNotificationsQuery()));
        Assert.Equal(1, (await World.As(World.SignerA).SendAsync(new ListNotificationsQuery())).TotalCount);

        Assert.True((await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);
        Assert.Equal(0, (await World.As(World.SignerA).SendAsync(new ListNotificationsQuery())).TotalCount);
    }

    [Fact]
    public async Task Only_the_author_sends_or_withdraws_and_a_state_cannot_be_set_directly()
    {
        var id = await CreateAsync(submit: false);

        Assert.Equal(ErrorType.Forbidden, (await World.As(World.RegistrarA).SendAsync(await SendingAsync(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(Guid.NewGuid(), DocumentStatus.InSigning, 1))).Failure());
        Assert.Equal(ErrorType.Validation, (await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Signed))).Failure());
        Assert.Equal(ErrorType.Validation, (await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Rejected))).Failure());
    }

    [Fact]
    public async Task A_completed_document_is_archived_by_its_author_or_a_document_manager()
    {
        var first = await CreateAsync(submit: true, signers: [World.SignerA]);
        var second = await CreateAsync(submit: true, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, first)).Ok();
        (await SignAsync(World.SignerA, second)).Ok();

        Assert.Equal(ErrorType.Forbidden, (await World.As(World.SignerA).SendAsync(new ChangeDocumentStatusCommand(first, DocumentStatus.Archived))).Failure());
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(first, DocumentStatus.Archived))).IsSuccess);
        Assert.True((await World.As(World.RegistrarA).SendAsync(new ChangeDocumentStatusCommand(second, DocumentStatus.Archived))).IsSuccess);
        Assert.Equal(DocumentStatus.Archived, (await GetAsync(World.AuthorA, first)).Status);
        Assert.Contains(AuditActions.DocumentArchived, World.Audit.Actions());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new ChangeDocumentStatusCommand(first, DocumentStatus.Archived))).Failure());
    }

    [Fact]
    public async Task An_archived_document_is_restored_with_the_state_it_had_by_its_author_or_a_document_manager()
    {
        var signed = await CreateAsync(submit: true, signers: [World.SignerA]);
        var rejected = await CreateAsync(submit: true, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, signed)).Ok();
        Assert.True((await World.As(World.SignerA).SendAsync(new RejectDocumentCommand(rejected, "Невірні дати"))).IsSuccess);
        var completed = (await GetAsync(World.AuthorA, signed)).CompletedAt;
        foreach (var id in new[] { signed, rejected })
        {
            Assert.False((await GetAsync(World.AuthorA, id)).Actions.CanRestore);
            Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Archived))).IsSuccess);
        }

        var archived = await GetAsync(World.AuthorA, signed);
        Assert.Equal((DocumentStatus.Archived, DocumentStatus.Signed), (archived.Status, archived.ArchivedFrom));
        Assert.True(archived.Actions.CanRestore);
        Assert.False(archived.Actions.CanArchive);
        Assert.False((await GetAsync(World.SignerA, signed)).Actions.CanRestore);

        Assert.Equal(ErrorType.Forbidden, (await World.As(World.SignerA).SendAsync(new RestoreDocumentCommand(signed))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new RestoreDocumentCommand(signed))).Failure());
        Assert.True((await World.As(World.AuthorA).SendAsync(new RestoreDocumentCommand(signed))).IsSuccess);
        Assert.True((await World.As(World.RegistrarA).SendAsync(new RestoreDocumentCommand(rejected))).IsSuccess);

        var restored = await GetAsync(World.AuthorA, signed);
        Assert.Equal((DocumentStatus.Signed, null, completed), (restored.Status, restored.ArchivedFrom, restored.CompletedAt));
        Assert.Single(restored.Signatures);
        Assert.Equal(DocumentStatus.Rejected, (await GetAsync(World.AuthorA, rejected)).Status);
        Assert.Contains(AuditActions.DocumentRestored, World.Audit.Actions());
    }

    [Fact]
    public async Task Only_an_archived_document_is_restored()
    {
        var id = await CreateAsync(submit: false);

        Assert.Equal(ErrorType.Validation, (await World.As(World.AuthorA).SendAsync(new RestoreDocumentCommand(id))).Failure());
        Assert.Equal(DocumentStatus.Draft, (await GetAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task A_document_in_signing_cannot_be_archived()
    {
        var id = await CreateAsync(submit: true);

        Assert.Equal(ErrorType.Validation, (await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Archived))).Failure());
    }

    [Fact]
    public async Task A_document_without_signatures_is_deleted_with_its_file()
    {
        var id = await CreateAsync(submit: true);
        var key = World.Files.In("documents").Single();

        Assert.Equal(ErrorType.Forbidden, (await World.As(World.SignerA).SendAsync(new DeleteDocumentCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new DeleteDocumentCommand(id))).Failure());
        Assert.True((await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);

        Assert.Empty(World.Db.Documents);
        Assert.Contains(key, World.Files.Deleted);
        Assert.Contains(AuditActions.DocumentDeleted, World.Audit.Actions());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).Failure());
    }

    [Fact]
    public async Task A_lost_answer_to_the_commit_creates_one_document()
    {
        // Review R9-E09: the strategy ran the body again and registered the same document twice, both naming one file.
        var lost = new LostCommits(chooses: static db => db.ChangeTracker.Entries<Document>().Any());
        await using var db = World.OpenContext(lost);

        var id = (await World.As(World.AuthorA, db).SendAsync(Create([World.SignerA], submit: true))).Ok();

        Assert.Equal(1, lost.Count);
        Assert.Equal([id], await World.Db.Documents.IgnoreAutoIncludes().Select(static d => d.Id).ToListAsync(TestContext.Current.CancellationToken));
        Assert.Single(World.Files.In("documents"));
        Assert.Equal(DocumentStatus.InSigning, (await GetAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task A_file_another_document_names_outlives_the_deleted_one()
    {
        // Review R9-E09: two documents that named one file; the deletion of the first left the second without it.
        var first = await CreateAsync(submit: false);
        var key = World.Files.In("documents").Single();
        var second = await CreateAsync(submit: false);
        await World.Db.Database.ExecuteSqlAsync($"UPDATE documents SET file_storage_key = {key} WHERE id = {second}", TestContext.Current.CancellationToken);
        World.Db.ChangeTracker.Clear();

        Assert.True((await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(first))).IsSuccess);
        Assert.DoesNotContain(key, World.Files.Deleted);

        World.Db.ChangeTracker.Clear();
        Assert.True((await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(second))).IsSuccess);
        Assert.Contains(key, World.Files.Deleted);
    }

    [Fact]
    public async Task A_document_manager_deletes_a_document_of_the_organization()
    {
        var id = await CreateAsync(submit: false);

        Assert.True((await World.As(World.RegistrarA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);
    }

    [Fact]
    public async Task A_signed_document_cannot_be_deleted()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, id)).Ok();

        Assert.False((await GetAsync(World.AuthorA, id)).Actions.CanDelete);
        Assert.Equal(ErrorType.Validation, (await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).Failure());
        Assert.NotEmpty(World.Db.Documents);
    }
}
