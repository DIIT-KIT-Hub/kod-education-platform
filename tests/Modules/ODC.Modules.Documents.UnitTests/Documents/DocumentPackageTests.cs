using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Packages.Commands.RemoveAnnex;
using ODC.Modules.Documents.Documents.Packages.Commands.ReorderAnnexes;
using ODC.Modules.Documents.Documents.Packages.Commands.UpdateAnnex;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Modules.Documents.Documents.Packages.Queries.ListAnnexes;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Commands.RevokeVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Persistence;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// A document with annexes: put together by its author, sent, decided on, signed, archived and deleted as one, seen by the
/// same people.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentPackageTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task An_annex_takes_the_route_the_type_and_a_number_after_the_main_documents()
    {
        var main = await RegisterAsync(submit: false);
        var first = (await AddAsync(main)).Ok();
        var second = (await AddAsync(main, "Кошторис")).Ok();

        var card = await ReadAsync(World.AuthorA, main);
        var annexes = await AnnexesAsync(World.AuthorA, main);
        Assert.Equal(2, card.AnnexCount);
        Assert.Null(card.MainDocument);
        Assert.Equal([first, second], annexes.Select(static a => a.Id));
        Assert.Equal([$"{card.RegistrationNumber}/1", $"{card.RegistrationNumber}/2"], annexes.Select(static a => a.RegistrationNumber));
        Assert.Equal(["Додаток 1 до «Наказ про відпустки»", "Кошторис"], annexes.Select(static a => a.Title));
        Assert.All(annexes, a => Assert.Equal((BuiltInDocumentTypes.Order, 0, 2, true), (a.Type.Id, a.SignedCount, a.SignersCount, a.CanBeDeleted)));

        var annex = await ReadAsync(World.AuthorA, first);
        Assert.Equal((main, card.RegistrationNumber), (annex.MainDocument?.Id, annex.MainDocument?.RegistrationNumber));
        Assert.Equal((false, false, false, false), (annex.Actions.CanEdit, annex.Actions.CanSubmit, annex.Actions.CanDelete, annex.Actions.CanArchive));
        Assert.Equal(2, World.Audit.Actions().Count(static a => a == AuditActions.DocumentAnnexAdded));
    }

    [Fact]
    public async Task An_annex_of_a_document_for_the_EU_goes_there_too()
    {
        var main = (await Author().SendAsync(Create([World.SignerA]) with { Signature = new SignatureChoiceDto(null, null, null, true) })).Ok();
        (await Author().SendAsync(new AddAnnexCommand(main, Upload("a.pdf")))).Ok();
        (await Author().SendAsync(new AddAnnexCommand(main, Upload("b.docx", "PK\u0003\u0004docx")))).Ok();

        Assert.Equal(
            [
                new SignatureProfileDto(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LT", International: true),
                new SignatureProfileDto(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LT", International: true),
            ],
            (await AnnexesAsync(World.AuthorA, main)).Select(static a => a.Signature));
    }

    [Fact]
    public async Task Annexes_are_renamed_reordered_and_removed_and_their_numbers_stay()
    {
        var main = await RegisterAsync(submit: false);
        var first = (await AddAsync(main)).Ok();
        var second = (await AddAsync(main)).Ok();
        var third = (await AddAsync(main)).Ok();

        Assert.True((await Author().SendAsync(new UpdateAnnexCommand(main, second, await RevisionAsync(second), "Графік", null, BuiltInDocumentTypes.Memo, []))).IsSuccess);
        Assert.True((await Author().SendAsync(new ReorderAnnexesCommand(main, [third, second, first]))).IsSuccess);
        var numbers = (await AnnexesAsync(World.AuthorA, main)).ToDictionary(static a => a.Id, static a => a.RegistrationNumber);
        Assert.True((await Author().SendAsync(new RemoveAnnexCommand(main, first))).IsSuccess);

        var left = await AnnexesAsync(World.AuthorA, main);
        Assert.Equal([(third, numbers[third]), (second, numbers[second])], left.Select(static a => (a.Id, a.RegistrationNumber)));
        Assert.Equal(("Графік", BuiltInDocumentTypes.Memo), (left[1].Title, left[1].Type.Id));
        Assert.Equal(2, (await ReadAsync(World.AuthorA, main)).AnnexCount);
        Assert.Single(World.Files.Deleted);

        // A number that stands is never given to another annex.
        (await AddAsync(main)).Ok();
        Assert.EndsWith("/4", (await AnnexesAsync(World.AuthorA, main))[2].RegistrationNumber, StringComparison.Ordinal);

        Assert.Equal(ErrorType.Conflict, (await Author().SendAsync(new ReorderAnnexesCommand(main, [third, second]))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Author().SendAsync(new RemoveAnnexCommand(main, first))).Failure());
    }

    [Fact]
    public async Task A_change_of_an_annex_made_from_an_earlier_revision_is_refused_and_leaves_the_revision_of_the_document()
    {
        var main = await RegisterAsync(submit: false);
        var annex = (await AddAsync(main)).Ok();
        var opened = Assert.Single(await AnnexesAsync(World.AuthorA, main)).Revision!.Value;
        UpdateAnnexCommand Change(string title) => new(main, annex, opened, title, null, BuiltInDocumentTypes.Order, []);

        Assert.True((await Author().SendAsync(Change("Перше вікно"))).IsSuccess);
        var stale = await Author().SendAsync(Change("Друге вікно"));

        Assert.Equal((ErrorType.Conflict, "concurrency"), (stale.Failure(), stale.Error?.Code));
        var kept = Assert.Single(await AnnexesAsync(World.AuthorA, main));
        Assert.Equal(("Перше вікно", (int?)(opened + 1)), (kept.Title, kept.Revision));

        // The open form of the document stays in step while its annexes change, and nobody else is told a revision.
        Assert.Equal(1, await RevisionAsync(main));
        Assert.True((await MoveAsync(main, DocumentStatus.InSigning)).IsSuccess);
        Assert.Null(Assert.Single(await AnnexesAsync(World.AuthorA, main)).Revision);
        Assert.Null(Assert.Single(await AnnexesAsync(World.SignerA, main)).Revision);
    }

    [Fact]
    public async Task A_package_is_sent_only_with_the_annexes_its_author_was_shown()
    {
        var main = await RegisterAsync(submit: false);
        var first = (await AddAsync(main)).Ok();
        var second = (await AddAsync(main)).Ok();
        async Task<ChangeDocumentStatusCommand> ShownAsync()
        {
            var card = await ReadAsync(World.AuthorA, main);
            return new(main, DocumentStatus.InSigning, card.Revision, [.. card.AnnexRevisions.Select(static a => new AnnexRevision(a.Id, a.Revision))]);
        }

        var shown = await ShownAsync();
        Assert.Equal([new AnnexRevision(first, 1), new AnnexRevision(second, 1)], shown.AnnexRevisions!);
        Assert.Empty((await ReadAsync(World.RegistrarA, main)).AnnexRevisions);
        Assert.Equal("concurrency", (await Author().SendAsync(shown with { AnnexRevisions = null })).Error?.Code);

        // An annex changed, moved, removed or added since: each time another package than the one shown.
        Assert.True((await Author().SendAsync(new UpdateAnnexCommand(main, second, 1, "Графік", null, BuiltInDocumentTypes.Memo, []))).IsSuccess);
        Assert.Equal("concurrency", (await Author().SendAsync(shown)).Error?.Code);
        shown = await ShownAsync();
        Assert.True((await Author().SendAsync(new ReorderAnnexesCommand(main, [second, first]))).IsSuccess);
        Assert.Equal("concurrency", (await Author().SendAsync(shown)).Error?.Code);
        shown = await ShownAsync();
        Assert.True((await Author().SendAsync(new RemoveAnnexCommand(main, first))).IsSuccess);
        Assert.Equal("concurrency", (await Author().SendAsync(shown)).Error?.Code);

        // A save that also sends asks the same, a save alone does not.
        var save = await DocumentChange.OfAsync(main, World, BuiltInDocumentTypes.Order);
        Assert.Equal("concurrency", (await Author().SendAsync(save with { Submit = true, AnnexRevisions = shown.AnnexRevisions })).Error?.Code);
        Assert.True((await Author().SendAsync(save)).IsSuccess);
        Assert.Equal([DocumentStatus.Draft, DocumentStatus.Draft], await StatesAsync(main, second));

        shown = await ShownAsync();
        Assert.True((await Author().SendAsync(save with { Revision = shown.Revision!.Value, Submit = true, AnnexRevisions = shown.AnnexRevisions })).IsSuccess);
        Assert.Equal([DocumentStatus.InSigning, DocumentStatus.InSigning], await StatesAsync(main, second));
    }

    [Fact]
    public async Task Only_the_author_changes_the_annexes_and_only_before_the_document_is_sent()
    {
        var draft = await RegisterAsync(submit: false);
        var annex = (await AddAsync(draft)).Ok();
        var sent = await RegisterAsync();

        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new AddAnnexCommand(draft, Upload()))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new ListAnnexesQuery(draft))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.RegistrarA).SendAsync(new AddAnnexCommand(draft, Upload()))).Failure());
        Assert.Equal(ErrorType.Conflict, (await AddAsync(sent)).Failure());

        // One level: an annex has no annexes, and no life of its own.
        Assert.Equal(DocumentPackages.InPackageCode, (await AddAsync(annex)).Error?.Code);
        Assert.Equal(DocumentPackages.InPackageCode, (await Author().SendAsync(new GetDocumentForEditQuery(annex))).Error?.Code);
        Assert.Equal(DocumentPackages.InPackageCode, (await Author().SendAsync(await SendingAsync(annex))).Error?.Code);
        Assert.Equal(DocumentPackages.InPackageCode, (await Author().SendAsync(new DeleteDocumentCommand(annex))).Error?.Code);
    }

    [Fact]
    public async Task A_document_has_at_most_twenty_annexes_and_each_file_is_checked()
    {
        var main = await RegisterAsync(submit: false);
        Assert.Equal(FileSignatures.Mismatch("a.pdf").Code, (await Author().SendAsync(new AddAnnexCommand(main, Upload("a.pdf", "не PDF")))).Error?.Code);
        Assert.Equal(ErrorType.Validation, (await Author().SendAsync(new AddAnnexCommand(main, Upload("a.exe", "MZ")))).Failure());
        for (var number = 0; number < Document.MaxAnnexes; number++)
        {
            (await AddAsync(main)).Ok();
        }

        var stored = World.Files.Stored.Count;
        Assert.Equal(ErrorType.Validation, (await AddAsync(main)).Failure());
        Assert.Equal(stored, World.Files.Stored.Count);
    }

    [Fact]
    public async Task The_package_is_sent_withdrawn_and_deleted_as_one()
    {
        var main = await RegisterAsync(submit: false);
        var annex = (await AddAsync(main)).Ok();

        Assert.True((await MoveAsync(main, DocumentStatus.InSigning)).IsSuccess);
        Assert.Equal([DocumentStatus.InSigning, DocumentStatus.InSigning], await StatesAsync(main, annex));
        Assert.Single(World.NotificationEvents.Received, r => r.UserId == World.SignerA.Id && r.Notification.Kind == NotificationKind.DocumentToSign);

        Assert.True((await MoveAsync(main, DocumentStatus.Draft)).IsSuccess);
        Assert.Equal([DocumentStatus.Draft, DocumentStatus.Draft], await StatesAsync(main, annex));

        Assert.True((await Author().SendAsync(new DeleteDocumentCommand(main))).IsSuccess);
        Assert.False(await Dated.Documents.AsNoTracking().AnyAsync(d => d.Id == main || d.Id == annex, Token));
        Assert.Equal(2, World.Files.Deleted.Count);
    }

    [Fact]
    public async Task One_task_in_the_lists_for_a_package()
    {
        var main = await RegisterAsync(submit: false);
        var annex = (await AddAsync(main)).Ok();
        Assert.True((await MoveAsync(main, DocumentStatus.InSigning)).IsSuccess);

        Assert.Equal(1, (await Member(World.SignerA).SendAsync(new GetDashboardQuery())).AwaitingMyDecision);
        var row = Assert.Single((await Member(World.SignerA).SendAsync(new ListDocumentsQuery { Scope = DocumentScope.AwaitingMe })).Ok().Items);
        Assert.Equal((main, 1, true), (row.Id, row.AnnexCount, row.CanAct));

        var all = (await Member(World.SignerA).SendAsync(new ListDocumentsQuery { ShowAnnexes = true })).Ok().Items;
        Assert.Equal(new[] { main, annex }.Order(), all.Select(static d => d.Id).Order());
        Assert.Equal(main, all.Single(d => d.Id == annex).PackageId);
    }

    [Fact]
    public async Task The_next_signer_waits_until_every_document_is_signed()
    {
        var main = await RegisterAsync(submit: false);
        var annex = (await AddAsync(main)).Ok();
        Assert.True((await MoveAsync(main, DocumentStatus.InSigning)).IsSuccess);

        (await SignInPackageAsync(World.SignerA, main)).Ok();
        var half = await ReadAsync(World.SignerA, main);
        Assert.Equal((false, true, false), (half.Actions.CanSign, half.Actions.CanReject, half.Actions.CanWithdraw));
        Assert.Equal((annex, true, 0), Assert.Single((await AnnexesAsync(World.SignerA, main)).Select(static a => (a.Id, a.CanSign, a.SignedCount))));
        Assert.False((await ReadAsync(World.SignerA2, main)).Actions.CanSign);
        Assert.Equal(1, (await Member(World.SignerA).SendAsync(new GetDashboardQuery())).AwaitingMyDecision);

        (await SignInPackageAsync(World.SignerA, annex)).Ok();
        Assert.Equal(0, (await Member(World.SignerA).SendAsync(new GetDashboardQuery())).AwaitingMyDecision);
        Assert.True((await ReadAsync(World.SignerA2, main)).Actions.CanSign);

        (await SignInPackageAsync(World.SignerA2, annex)).Ok();
        Assert.Equal(DocumentStatus.InSigning, (await ReadAsync(World.AuthorA, main)).Status);
        (await SignInPackageAsync(World.SignerA2, main)).Ok();
        Assert.Equal([DocumentStatus.Signed, DocumentStatus.Signed], await StatesAsync(main, annex));
        Assert.Single(World.NotificationEvents.Received, r => r.UserId == World.AuthorA.Id && r.Notification.Kind == NotificationKind.DocumentSigned);

        // What is signed stays whole.
        Assert.Equal(ErrorType.Conflict, (await AddAsync(main)).Failure());
        Assert.False((await Author().SendAsync(new DeleteDocumentCommand(main))).IsSuccess);
        Assert.True((await MoveAsync(main, DocumentStatus.Archived)).IsSuccess);
        Assert.Equal([DocumentStatus.Archived, DocumentStatus.Archived], await StatesAsync(main, annex));
    }

    [Fact]
    public async Task One_decision_and_one_refusal_stand_for_every_document()
    {
        var main = await PackageOfApprovalsAsync();
        var annex = Assert.Single(await AnnexesAsync(World.AuthorA, main)).Id;
        var sent = (await ReadAsync(World.SignerA, main)).SubmittedAt!.Value;
        Assert.Equal(DocumentPackages.InPackageCode, (await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(annex, sent, null))).Error?.Code);
        Assert.True((await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(main, sent, "Згода"))).IsSuccess);
        Assert.Equal([DocumentStatus.Approved, DocumentStatus.Approved], await StatesAsync(main, annex));

        var refused = await RegisterAsync(submit: false);
        var other = (await AddAsync(refused)).Ok();
        Assert.True((await MoveAsync(refused, DocumentStatus.InSigning)).IsSuccess);
        (await SignInPackageAsync(World.SignerA, refused)).Ok();
        await RefuseAsync(refused, World.SignerA);
        Assert.Equal([DocumentStatus.Rejected, DocumentStatus.Rejected], await StatesAsync(refused, other));
    }

    [Fact]
    public async Task An_annex_is_seen_by_whoever_sees_the_main_document()
    {
        var main = await RegisterAsync(submit: false, World.SignerA, World.SignerB);
        var annex = (await AddAsync(main)).Ok();
        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerB).SendAsync(new GetDocumentQuery(annex))).Failure());
        Assert.True((await MoveAsync(main, DocumentStatus.InSigning)).IsSuccess);

        Assert.Equal(annex, Assert.Single((await Guest(World.SignerB).SendAsync(new ListAnnexesQuery(main))).Ok()).Id);
        Assert.Equal(main, (await Guest(World.SignerB).SendAsync(new GetDocumentQuery(annex))).Ok().MainDocument?.Id);
        foreach (var id in new[] { main, annex })
        {
            Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetDocumentQuery(id))).Failure());
        }
    }

    [Fact]
    public async Task An_annex_changed_during_a_correction_is_shown_as_it_was_sent()
    {
        var main = await RegisterAsync(submit: false, World.SignerA);
        var annex = (await AddAsync(main, "Кошторис")).Ok();
        Assert.True((await MoveAsync(main, DocumentStatus.InSigning)).IsSuccess);
        await RefuseAsync(main, World.SignerA);
        Pass(TimeSpan.FromMinutes(1));

        Assert.True((await Author().SendAsync(new UpdateAnnexCommand(main, annex, await RevisionAsync(annex), "Інший кошторис", null, BuiltInDocumentTypes.Order, [], Upload("new.pdf", "%PDF-1.4 new")))).IsSuccess);
        (await AddAsync(main, "Ще один")).Ok();

        Assert.Equal("Кошторис", Assert.Single(await AnnexesAsync(World.SignerA, main)).Title);
        Assert.Equal(1, (await ReadAsync(World.SignerA, main)).AnnexCount);
        Assert.Equal(["Інший кошторис", "Ще один"], (await AnnexesAsync(World.AuthorA, main)).Select(static a => a.Title));
    }

    [Fact]
    public async Task The_code_of_a_document_leads_to_its_annexes_and_ends_with_theirs()
    {
        var main = await RegisterAsync(submit: false, World.SignerA);
        var annex = (await AddAsync(main, "Таємна назва")).Ok();
        Assert.True((await MoveAsync(main, DocumentStatus.InSigning)).IsSuccess);
        (await SignInPackageAsync(World.SignerA, main)).Ok();
        (await SignInPackageAsync(World.SignerA, annex)).Ok();

        var code = (await Author().SendAsync(new CreateVerificationCodeCommand(main))).Ok();
        var protocol = (await Author().SendAsync(new GetDocumentVerificationQuery(main))).Ok();
        var listed = Assert.Single(protocol.Annexes);
        Assert.Equal((annex, "Таємна назва", 1), (listed.Id, listed.Title, listed.SignatureCount));
        Assert.NotNull(listed.VerificationAddress);

        var facts = await VerifyAsync(code.Address!);
        var shown = Assert.Single(facts.Annexes);
        Assert.Equal((listed.RegistrationNumber, listed.File.Sha256, listed.VerificationAddress), (shown.RegistrationNumber, shown.FileSha256, shown.VerificationAddress));
        var ofAnnex = await VerifyAsync(shown.VerificationAddress!);
        Assert.Equal((facts.RegistrationNumber, 0), (ofAnnex.MainDocumentNumber, ofAnnex.Annexes.Count));

        Assert.True((await Author().SendAsync(new RevokeVerificationCodeCommand(main))).IsSuccess);
        Assert.False(await Dated.DocumentVerificationCodes.AsNoTracking().AnyAsync(static c => c.RevokedAt == null, Token));
    }

    /// <summary>
    /// The author of the documents.
    /// </summary>
    /// <returns>Their session.</returns>
    private DocumentWorld.Session Author() => Member(World.AuthorA);

    /// <summary>
    /// Reads what a public address opens to anybody.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The facts.</returns>
    private async Task<VerifiedDocumentDto> VerifyAsync(string address)
    {
        var code = VerificationAddress.Read(address[(address.LastIndexOf('/') + 1)..]);
        var facts = await Author().Get<PublicVerification>().FindAsync(VerificationCodes.HashOf(code!.Code), Token);
        return facts ?? throw new InvalidOperationException("The address opens nothing.");
    }

    /// <summary>
    /// Adds an annex as the author.
    /// </summary>
    /// <param name="main">The main document.</param>
    /// <param name="title">The title (the default one when none is given).</param>
    /// <returns>The result.</returns>
    private Task<Result<Guid>> AddAsync(Guid main, string? title = null) => Author().SendAsync(new AddAnnexCommand(main, Upload("annex.pdf", $"%PDF-1.4 {Guid.NewGuid()}"), title));

    /// <summary>
    /// Sends, withdraws or archives a document as its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="status">The state asked for.</param>
    /// <returns>The result.</returns>
    private async Task<Result> MoveAsync(Guid id, DocumentStatus status) => await Author().SendAsync(await SendingAsync(id) with { Status = status });

    /// <summary>
    /// Reads a card.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="id">The document.</param>
    /// <returns>The card.</returns>
    private async Task<DocumentDetailsDto> ReadAsync(User user, Guid id) => (await Member(user).SendAsync(new GetDocumentQuery(id))).Ok();

    /// <summary>
    /// Lists the annexes of a document.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="main">The document.</param>
    /// <returns>The annexes.</returns>
    private async Task<IReadOnlyList<AnnexDto>> AnnexesAsync(User user, Guid main) => (await Member(user).SendAsync(new ListAnnexesQuery(main))).Ok();

    /// <summary>
    /// Reads the states of documents.
    /// </summary>
    /// <param name="ids">The documents.</param>
    /// <returns>Their states in the same order.</returns>
    private async Task<IReadOnlyList<DocumentStatus>> StatesAsync(params Guid[] ids)
    {
        var states = await Dated.Documents.AsNoTracking().Where(d => ids.Contains(d.Id)).ToDictionaryAsync(static d => d.Id, static d => d.Status, Token);
        return [.. ids.Select(id => states[id])];
    }

    /// <summary>
    /// Registers and sends a document with one annex for the approval of signer A.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> PackageOfApprovalsAsync()
    {
        var command = Create([], submit: false) with { Stages = [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve))] };
        var main = (await Author().SendAsync(command)).Ok();
        (await AddAsync(main)).Ok();
        Assert.True((await MoveAsync(main, DocumentStatus.InSigning)).IsSuccess);
        return main;
    }

    /// <summary>
    /// Signs one document of a package on a context of its own, as the signing window does with each of them.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="id">The document.</param>
    /// <returns>The result.</returns>
    private async Task<Result<Guid>> SignInPackageAsync(User signer, Guid id)
    {
        var card = await ReadAsync(signer, id);
        var bytes = DocumentWorld.ScriptedSignatureVerifier.File([.. card.Signatures.Select(static s => s.Certificate.SerialNumber), signer.Email!]);
        return await Member(signer).SendAsync(new AddSignatureCommand(
            id,
            SignatureFormat.CAdES,
            SignaturePackaging.Detached,
            SignatureChain.DefaultLevelOf(SignatureFormat.CAdES),
            KeyMediaType.File,
            new FileUpload(new MemoryStream(bytes), "signature.p7s", "application/pkcs7-signature", bytes.Length),
            card.CombinedSignatureId));
    }
}
