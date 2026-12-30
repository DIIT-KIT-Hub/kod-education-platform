using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Annulment.Commands.StartAnnulment;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.RestoreDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Comments.Commands.AddDocumentComment;
using ODC.Modules.Documents.Documents.Comments.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Queries.ListDocumentLinks;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;
using ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintVerificationProtocol;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The annulment of a completed document by agreement of its parties: who begins it, what the act says, what the last
/// signature, a refusal and a withdrawal change, and how every reader tells the state.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AnnulmentTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    private const string Reason = "Дати відпустки змінилися.";

    [Fact]
    public async Task The_last_signature_under_the_act_annuls_the_document()
    {
        var id = await SignedAsync();
        Assert.True((await CardAsync(World.AuthorA, id)).Actions.CanAnnul);
        Assert.False((await CardAsync(World.SignerA, id)).Actions.CanAnnul);
        var act = (await StartAsync(World.AuthorA, id)).Ok();

        // Everybody who signed is asked, all at once.
        var agreement = await CardAsync(World.SignerA2, act);
        Assert.Equal((DocumentStatus.InSigning, BuiltInDocumentTypes.Act), (agreement.Status, agreement.Type.Id));
        Assert.Equal([World.SignerA.Id, World.SignerA2.Id], Assert.Single(agreement.Stages).Participants.Select(static p => p.UserId));
        Assert.Equal((id, false), (agreement.Annuls?.Id, agreement.Annuls?.IsAnnulled));
        await AgreeAsync(World.SignerA2, act);

        var pending = await CardAsync(World.SignerA, id);
        Assert.Equal(DocumentStatus.Signed, pending.Status);
        Assert.Equal(((DateTimeOffset?)null, act, Reason, 1, 2), (pending.Annulment?.AnnulledAt, pending.Annulment?.ActId, pending.Annulment?.Reason, pending.Annulment?.Agreed, pending.Annulment?.Parties));
        Assert.False((await CardAsync(World.AuthorA, id)).Actions.CanAnnul);

        Pass(TimeSpan.FromHours(1));
        await AgreeAsync(World.SignerA, act);

        var annulled = await CardAsync(World.AuthorA, id);
        Assert.Equal((DocumentStatus.Annulled, World.Clock.Now, act), (annulled.Status, annulled.Annulment?.AnnulledAt, annulled.Annulment?.ActId));
        Assert.Equal(2, annulled.Signatures.Count);
        Assert.Equal(DocumentStatus.Signed, (await CardAsync(World.AuthorA, act)).Status);
        Assert.True((await CardAsync(World.AuthorA, act)).Annuls?.IsAnnulled);
        var link = Assert.Single((await Member(World.AuthorA).SendAsync(new ListDocumentLinksQuery(id))).Ok().Items);
        Assert.Equal((DocumentLinkKind.Annuls, true, act), (link.Kind, link.IsIncoming, link.DocumentId));
        Assert.Contains((World.AuthorA.Id, NotificationKind.DocumentAnnulled), Told());
        Assert.Contains((World.SignerA2.Id, NotificationKind.DocumentAnnulled), Told());
        Assert.Equal([AuditActions.DocumentAnnulmentStarted, AuditActions.DocumentAnnulled], AnnulmentTrail());
    }

    [Fact]
    public async Task The_act_says_what_is_annulled_word_for_word()
    {
        var id = await SignedAsync();
        var original = await CardAsync(World.AuthorA, id);
        var act = (await StartAsync(World.AuthorA, id, "Перший рядок\r\nдругий рядок  ")).Ok();

        var stored = await Dated.Documents.AsNoTracking().SingleAsync(d => d.Id == act, Token);
        Assert.Equal($"Акт про анулювання документа № {original.RegistrationNumber}", stored.Title);
        Assert.Equal(World.AuthorA.Id, stored.AuthorId);
        Assert.Equal(World.World.AHr.Id, stored.OrganizationUnitId);
        var expected = string.Join(
            '\n',
            "Акт про анулювання документа",
            string.Empty,
            $"Організація: {World.World.A.Name}",
            $"Документ: № {original.RegistrationNumber} «Наказ про відпустки»",
            "Дата документа: 21.10.2026",
            $"SHA-256 файлу документа: {original.File.Sha256}",
            string.Empty,
            "Документ підписали:",
            "1. Бондар Богдан, 21.10.2026",
            "2. Василенко Віра, 21.10.2026",
            string.Empty,
            "Причина анулювання:",
            "Перший рядок",
            "другий рядок",
            string.Empty,
            "Дата складання акта: 21.10.2026",
            string.Empty,
            "Сторони погоджуються вважати документ анульованим з моменту, коли останній із них підпише цей акт.",
            string.Empty);
        Assert.Equal(expected, Encoding.UTF8.GetString(World.Files.Stored[stored.File.StorageKey]));
    }

    [Fact]
    public async Task Only_the_author_or_a_manager_begins_it_and_only_of_a_completed_document()
    {
        var sent = await RegisterAsync();
        Assert.Equal(ErrorType.Conflict, (await StartAsync(World.AuthorA, sent)).Failure());
        await SignAllAsync(sent);

        Assert.Equal(ErrorType.Forbidden, (await StartAsync(World.SignerA, sent)).Failure());
        Assert.Equal(ErrorType.NotFound, (await StartAsync(World.SignerS, sent)).Failure());
        Assert.Equal(ErrorType.Validation, (await StartAsync(World.AuthorA, sent, "  ")).Failure());
        var act = (await StartAsync(World.RegistrarA, sent)).Ok();

        Assert.Equal(AnnulmentRules.InProgressCode, (await StartAsync(World.AuthorA, sent)).Error?.Code);
        Assert.Equal(ErrorType.Conflict, (await StartAsync(World.RegistrarA, act)).Failure());
    }

    [Fact]
    public async Task A_guest_begins_nothing()
    {
        var id = await RegisterAsync(submit: true, World.SignerB);
        await AgreeAsync(World.SignerB, id);

        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new StartAnnulmentCommand(id, Reason))).Failure());
        Assert.Equal(DocumentStatus.Signed, (await CardAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task A_party_who_can_sign_no_more_is_named_and_nothing_begins()
    {
        var id = await SignedAsync();
        World.Db.ChangeTracker.Clear();
        var gone = await World.Db.Members.Include(static m => m.Positions).SingleAsync(m => m.Id == World.SignerA.Id, Token);
        gone.SetPositions([]);
        gone.Leave(World.Clock.Now);
        await World.Db.SaveChangesAsync(Token);

        var refused = await StartAsync(World.AuthorA, id);
        Assert.Equal(AnnulmentRules.PartiesUnavailableCode, refused.Error?.Code);
        Assert.Contains("Бондар Богдан", refused.Error!.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Василенко", refused.Error.Message, StringComparison.Ordinal);
        Assert.Null((await CardAsync(World.AuthorA, id)).Annulment);
    }

    [Fact]
    public async Task A_refusal_leaves_the_document_in_force_and_the_act_may_be_offered_again()
    {
        var id = await SignedAsync();
        var act = (await StartAsync(World.AuthorA, id)).Ok();
        await AgreeAsync(World.SignerA, act);
        await RefuseAsync(act, World.SignerA2);

        var card = await CardAsync(World.AuthorA, id);
        Assert.Equal((DocumentStatus.Signed, true), (card.Status, card.Actions.CanAnnul));
        Assert.Null(card.Annulment);
        var refused = await CardAsync(World.AuthorA, act);
        Assert.Equal(DocumentStatus.Rejected, refused.Status);
        Assert.Equal((false, false, false), (refused.Actions.CanEdit, refused.Actions.CanSubmit, refused.Actions.CanDelete));
        Assert.False((await Member(World.AuthorA).SendAsync(await SendingAsync(act))).IsSuccess);
        Assert.False((await Member(World.AuthorA).SendAsync(new DeleteDocumentCommand(act))).IsSuccess);
        Assert.Equal([AuditActions.DocumentAnnulmentStarted, AuditActions.DocumentAnnulmentDeclined], AnnulmentTrail());

        Assert.NotEqual(act, (await StartAsync(World.AuthorA, id)).Ok());
    }

    [Fact]
    public async Task A_withdrawn_act_leaves_the_document_in_force()
    {
        var id = await SignedAsync();
        var act = (await StartAsync(World.AuthorA, id)).Ok();
        await AgreeAsync(World.SignerA, act);

        Assert.True((await CardAsync(World.AuthorA, act)).Actions.CanWithdraw);
        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(act, DocumentStatus.Draft))).IsSuccess);

        Assert.Equal(DocumentStatus.Rejected, (await CardAsync(World.AuthorA, act)).Status);
        Assert.Null((await CardAsync(World.AuthorA, id)).Annulment);
        World.Db.ChangeTracker.Clear();
        Assert.False((await World.As(World.SignerA2).SendAsync(new BeginSigningTurnCommand(act))).IsSuccess);
    }

    [Fact]
    public async Task The_parties_are_asked_a_limited_number_of_times()
    {
        World.Annulment.AttemptsPerDocument = 1;
        var id = await SignedAsync();
        await RefuseAsync((await StartAsync(World.AuthorA, id)).Ok(), World.SignerA);

        Assert.Equal(AnnulmentRules.LimitCode, (await StartAsync(World.AuthorA, id)).Error?.Code);
    }

    [Fact]
    public async Task An_approved_document_is_annulled_by_the_approvals_of_the_act()
    {
        var id = (await Member(World.AuthorA).SendAsync(Create([], submit: true) with { Stages = [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve))] })).Ok();
        await ApproveAsync(World.SignerA, id);
        var act = (await StartAsync(World.AuthorA, id)).Ok();
        Assert.Equal(ParticipantRole.Approve, Assert.Single((await CardAsync(World.SignerA, act)).Participants()).Role);

        await ApproveAsync(World.SignerA, act);

        Assert.Equal(DocumentStatus.Approved, (await CardAsync(World.AuthorA, act)).Status);
        Assert.Equal(DocumentStatus.Annulled, (await CardAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task The_card_names_the_parties_only_to_whoever_may_begin_an_annulment()
    {
        var signed = await RegisterAsync(submit: true, World.SignerA2, World.SignerA);
        Assert.Empty((await CardAsync(World.AuthorA, signed)).AnnulmentParties);
        await AgreeAsync(World.SignerA2, signed);
        await AgreeAsync(World.SignerA, signed);

        var parties = (await CardAsync(World.RegistrarA, signed)).AnnulmentParties;
        Assert.Equal(
            [(World.SignerA2.Id, World.SignerA2.FullName, ParticipantRole.Sign), (World.SignerA.Id, World.SignerA.FullName, ParticipantRole.Sign)],
            parties.Select(static p => (p.Id, p.FullName, p.Role)));
        Assert.All(parties, static p => Assert.NotNull(p.Position));
        Assert.Empty((await CardAsync(World.SignerA, signed)).AnnulmentParties);

        // Once the act is on its way nobody begins another one.
        (await StartAsync(World.AuthorA, signed)).Ok();
        Assert.Empty((await CardAsync(World.AuthorA, signed)).AnnulmentParties);

        var approved = (await Member(World.AuthorA).SendAsync(Create([], submit: true) with { Stages = [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve))] })).Ok();
        await ApproveAsync(World.SignerA, approved);
        var approver = Assert.Single((await CardAsync(World.AuthorA, approved)).AnnulmentParties);
        Assert.Equal((World.SignerA.Id, ParticipantRole.Approve), (approver.Id, approver.Role));
    }

    [Fact]
    public async Task Every_reader_tells_that_the_document_is_annulled()
    {
        var id = await SignedAsync();
        var code = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        var act = (await StartAsync(World.AuthorA, id)).Ok();
        Assert.Equal((VerifiedDocumentState.Signed, (DateTimeOffset?)null), StateOf(await FindAsync(code.Code!)));
        await AgreeAsync(World.SignerA, act);
        await AgreeAsync(World.SignerA2, act);

        var row = Assert.Single((await Member(World.AuthorA).SendAsync(new ListDocumentsQuery { Status = DocumentStatus.Annulled })).Ok().Items);
        Assert.Equal((id, DocumentStatus.Annulled), (row.Id, row.Status));
        Assert.DoesNotContain((await Member(World.AuthorA).SendAsync(new ListDocumentsQuery { Status = DocumentStatus.Signed })).Ok().Items, r => r.Id == id);

        // Anybody with the code learns that it is annulled and since when, never why.
        var facts = await FindAsync(code.Code!);
        Assert.Equal((VerifiedDocumentState.Annulled, (DateTimeOffset?)World.Clock.Now), StateOf(facts));
        Assert.DoesNotContain(Reason, facts!.ToString(), StringComparison.Ordinal);

        var protocol = (await Member(World.SignerA).SendAsync(new GetDocumentVerificationQuery(id))).Ok();
        Assert.Equal((World.Clock.Now, 2), (protocol.AnnulledAt, protocol.Signatures.Count));
        Assert.NotNull(protocol.AnnulmentActNumber);

        // The world only records the audit entries, and the history reads the trail: they are written there as the pipeline does.
        await using (var trail = World.OpenContext())
        {
            trail.AuditEntries.AddRange(AnnulmentTrail().Select(a => new AuditEntry(World.Clock.Now, a, World.AuthorA.Id, null, nameof(Document), id.ToString(), null, null)));
            await trail.SaveChangesAsync(Token);
        }

        var history = (await Member(World.AuthorA).SendAsync(new GetDocumentHistoryQuery(id))).Ok().Events.Select(static e => e.Type).ToList();
        Assert.Contains(DocumentHistoryEventType.AnnulmentStarted, history);
        Assert.Contains(DocumentHistoryEventType.Annulled, history);
        Assert.Equal(DocumentSigningStage.Annulled, (await Member(World.AuthorA).Get<IDocumentFacts>().GetSigningAsync(id, Token))?.Stage);
    }

    [Fact]
    public async Task Both_printed_sheets_say_that_the_document_is_annulled_and_not_why()
    {
        var id = await AnnulledAsync();
        var number = (await CardAsync(World.AuthorA, id)).Annulment!.ActNumber;

        var sheet = (await Member(World.SignerA).SendAsync(new PrintSignatureSheetQuery(id))).Ok();
        var protocol = (await Member(World.SignerA).SendAsync(new PrintVerificationProtocolQuery(id))).Ok();

        foreach (var file in new[] { sheet, protocol })
        {
            var text = await SavedFiles.PdfTextAsync(file);
            Assert.True(SavedFiles.Holds(text, "АНУЛЬОВАНО"));
            Assert.True(SavedFiles.Holds(text, "За згодою сторін він не чинний з"));
            Assert.True(SavedFiles.Holds(text, $"Акт про анулювання № {number}"));
            Assert.False(SavedFiles.Holds(text, Reason));
        }
    }

    [Fact]
    public async Task An_annulled_document_is_read_only()
    {
        var id = await AnnulledAsync();
        World.Db.ChangeTracker.Clear();
        Assert.Equal(ErrorType.Conflict, (await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).Failure());
        Assert.False((await SignAsync(World.SignerA, id)).IsSuccess);

        Assert.Equal(DocumentCommentDesk.ClosedErrorCode, (await Member(World.AuthorA).SendAsync(new AddDocumentCommentCommand(id, "Запитання"))).Error?.Code);
        Assert.False((await Member(World.AuthorA).SendAsync(await SendingAsync(id))).IsSuccess);
        Assert.False((await Member(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);
        Assert.False((await Member(World.SignerA).SendAsync(new RejectDocumentCommand(id, "Пізно"))).IsSuccess);
        Assert.Equal(ErrorType.Conflict, (await StartAsync(World.AuthorA, id)).Failure());

        // It is no longer in force, so nothing replaces it; another link stays possible, but never the cabinet's own.
        var draft = await RegisterAsync(submit: false);
        Assert.False((await LinkAsync(draft, id, DocumentLinkKind.Replaces)).IsSuccess);
        Assert.False((await LinkAsync(draft, id, DocumentLinkKind.Annuls)).IsSuccess);
        Assert.True((await LinkAsync(draft, id, DocumentLinkKind.Related)).IsSuccess);
    }

    [Fact]
    public async Task The_archive_keeps_the_state_and_takes_the_act_along()
    {
        var id = await SignedAsync();
        var act = (await StartAsync(World.AuthorA, id)).Ok();
        Assert.False((await ArchiveAsync(id)).IsSuccess);
        await AgreeAsync(World.SignerA, act);
        await AgreeAsync(World.SignerA2, act);
        Assert.False((await ArchiveAsync(act)).IsSuccess);

        Assert.True((await ArchiveAsync(id)).IsSuccess);
        Assert.Equal(DocumentStatus.Archived, (await CardAsync(World.AuthorA, act)).Status);
        var archived = await CardAsync(World.AuthorA, id);
        Assert.Equal((DocumentStatus.Archived, true), (archived.Status, archived.Annulment?.AnnulledAt is not null));
        Assert.False((await Member(World.AuthorA).SendAsync(new RestoreDocumentCommand(act))).IsSuccess);

        Assert.True((await Member(World.AuthorA).SendAsync(new RestoreDocumentCommand(id))).IsSuccess);
        Assert.Equal(DocumentStatus.Annulled, (await CardAsync(World.AuthorA, id)).Status);
        Assert.Equal(DocumentStatus.Signed, (await CardAsync(World.AuthorA, act)).Status);
    }

    /// <summary>
    /// The state and the moment of the annulment the public page shows.
    /// </summary>
    /// <param name="facts">The public facts.</param>
    /// <returns>The state and the moment.</returns>
    private static (VerifiedDocumentState? State, DateTimeOffset? AnnulledAt) StateOf(VerifiedDocumentDto? facts) => (facts?.State, facts?.AnnulledAt);

    /// <summary>
    /// Registers a document both of its signers have signed.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> SignedAsync()
    {
        var id = await RegisterAsync();
        await SignAllAsync(id);
        return id;
    }

    /// <summary>
    /// Signs a document of the two usual signers, one a minute after the other.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>A task that completes when both signed.</returns>
    private async Task SignAllAsync(Guid id)
    {
        await AgreeAsync(World.SignerA, id);
        Pass(TimeSpan.FromMinutes(1));
        await AgreeAsync(World.SignerA2, id);
    }

    /// <summary>
    /// Registers a document and has its parties annul it.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> AnnulledAsync()
    {
        var id = await SignedAsync();
        await SignAllAsync((await StartAsync(World.AuthorA, id)).Ok());
        return id;
    }

    /// <summary>
    /// Begins the annulment of a document.
    /// </summary>
    /// <param name="user">Who begins it.</param>
    /// <param name="id">The document.</param>
    /// <param name="reason">The reason.</param>
    /// <returns>The act, or the refusal.</returns>
    private Task<Result<Guid>> StartAsync(User user, Guid id, string reason = Reason) => Member(user).SendAsync(new StartAnnulmentCommand(id, reason));

    /// <summary>
    /// Signs a document; the shared context forgets first what other requests changed meanwhile.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task that completes when the signature is stored.</returns>
    private async Task AgreeAsync(User signer, Guid id)
    {
        World.Db.ChangeTracker.Clear();
        (await SignAsync(signer, id)).Ok();
    }

    /// <summary>
    /// Approves the sending of a document its approver sees.
    /// </summary>
    /// <param name="user">The approver.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task that completes when the approval is stored.</returns>
    private async Task ApproveAsync(User user, Guid id)
    {
        var sent = (await CardAsync(user, id)).SubmittedAt!.Value;
        Assert.True((await Member(user).SendAsync(new ApproveDocumentCommand(id, sent, null))).IsSuccess);
    }

    /// <summary>
    /// Archives a document as its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The result.</returns>
    private Task<Result> ArchiveAsync(Guid id) => Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Archived));

    /// <summary>
    /// Links a document of the author to another one.
    /// </summary>
    /// <param name="from">The document the link is made from.</param>
    /// <param name="to">The other document.</param>
    /// <param name="kind">What the first is to the other.</param>
    /// <returns>The link, or the refusal.</returns>
    private Task<Result<Guid>> LinkAsync(Guid from, Guid to, DocumentLinkKind kind) => Member(World.AuthorA).SendAsync(new AddDocumentLinkCommand(from, to, kind));

    /// <summary>
    /// Reads the card of a document afresh.
    /// </summary>
    /// <param name="user">The reader.</param>
    /// <param name="id">The document.</param>
    /// <returns>The card.</returns>
    private async Task<DocumentDetailsDto> CardAsync(User user, Guid id)
        => (await Member(user).SendAsync(new GetDocumentQuery(id))).Ok();

    /// <summary>
    /// Looks a code up as the public page does.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The public facts, or <see langword="null"/>.</returns>
    private Task<VerifiedDocumentDto?> FindAsync(string code)
        => Member(World.AuthorA).Get<PublicVerification>().FindAsync(VerificationCodes.HashOf(code.Replace("-", string.Empty, StringComparison.Ordinal)), Token);

    /// <summary>
    /// The audited steps of annulments, in their order.
    /// </summary>
    /// <returns>The action codes.</returns>
    private IEnumerable<string> AnnulmentTrail()
        => World.Audit.Actions().Where(static a => a is AuditActions.DocumentAnnulmentStarted or AuditActions.DocumentAnnulmentDeclined or AuditActions.DocumentAnnulled);

    /// <summary>
    /// Who was told of what, in the order of the notifications.
    /// </summary>
    /// <returns>The recipients with the kinds.</returns>
    private List<(Guid UserId, NotificationKind Kind)> Told() => [.. World.NotificationEvents.Received.Select(static r => (r.UserId, r.Notification.Kind))];
}
