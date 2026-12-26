using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Options;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The signing turn, the signature chain, declining and the notifications of the route.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class DocumentSigningTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_signer_whose_turn_it_is_takes_the_signing_turn_and_others_wait()
    {
        var id = await CreateAsync(submit: true, parallel: true);

        var session = (await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).Ok();
        Assert.Equal(DocumentWorld.Start + SignatureChain.TurnDuration, session.TurnExpiresAt);
        Assert.Null(session.BaseSignatureId);

        var waiting = await World.As(World.SignerA2).SendAsync(new BeginSigningTurnCommand(id));
        Assert.Equal(ErrorType.Conflict, waiting.Failure());
        Assert.Equal("signing_turn", waiting.Error?.Code);
        Assert.Contains("Бондар Богдан", waiting.Error?.Message, StringComparison.Ordinal);

        // The same signer renews the turn; once it is given up the other signer may take it.
        Assert.True((await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).IsSuccess);
        Assert.True((await World.As(World.SignerA).SendAsync(new EndSigningTurnCommand(id))).IsSuccess);
        Assert.True((await World.As(World.SignerA2).SendAsync(new BeginSigningTurnCommand(id))).IsSuccess);
    }

    [Fact]
    public async Task Two_signers_taking_the_turn_at_the_same_moment_get_it_once()
    {
        // Review M29: both read a document nobody holds and both take the turn; the row version lets one save win, and
        // the other, reading again, finds the turn taken.
        var id = await CreateAsync(submit: true, parallel: true);
        var gate = new SaveGate(2);
        var meetFirst = new MeetBeforeSaving(gate);
        var meetSecond = new MeetBeforeSaving(gate);
        await using var first = World.OpenContext(meetFirst);
        await using var second = World.OpenContext(meetSecond);
        var signerA = World.As(World.SignerA, first);
        var signerA2 = World.As(World.SignerA2, second);

        var results = await Task.WhenAll(
            Task.Run(() => meetFirst.AttendAsync(() => signerA.SendAsync(new BeginSigningTurnCommand(id)))),
            Task.Run(() => meetSecond.AttendAsync(() => signerA2.SendAsync(new BeginSigningTurnCommand(id)))));

        Assert.Single(results, static r => r.IsSuccess);
        var refused = Assert.Single(results, static r => !r.IsSuccess);
        Assert.Equal("signing_turn", refused.Error?.Code);
        await using var check = World.OpenContext();
        var holder = (await check.Documents.AsNoTracking().SingleAsync(d => d.Id == id, TestContext.Current.CancellationToken)).SigningTurnUserId;
        Assert.Equal(results[0].IsSuccess ? World.SignerA.Id : World.SignerA2.Id, holder);
    }

    [Fact]
    public async Task Requests_on_contexts_of_their_own_read_the_accounts_through_master_contexts_of_their_own()
    {
        // Review R7-Y01: the test above flickered because both requests read the taxpayer number through the world's one
        // master context at the same moment. As in production (a scope per request), each request on an organization
        // context of its own has a master context of its own, while the world's shared request keeps the shared one.
        await using var first = World.OpenContext();
        await using var second = World.OpenContext();

        var one = World.As(World.SignerA, first).Get<MasterDbContext>();
        var other = World.As(World.SignerA2, second).Get<MasterDbContext>();

        Assert.NotSame(one, other);
        Assert.NotSame(World.World.Master, one);
        Assert.NotSame(World.World.Master, other);
        Assert.Same(World.World.Master, World.As(World.SignerA).Get<MasterDbContext>());
        Assert.Equal(World.SignerA.TaxNumber, (await one.Users.AsNoTracking().SingleAsync(u => u.Id == World.SignerA.Id, TestContext.Current.CancellationToken)).TaxNumber);
    }

    [Fact]
    public async Task A_forgotten_turn_expires_after_ten_minutes()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        (await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).Ok();

        World.Clock.Now += SignatureChain.TurnDuration + TimeSpan.FromSeconds(1);

        Assert.True((await World.As(World.SignerA2).SendAsync(new BeginSigningTurnCommand(id))).IsSuccess);
    }

    [Fact]
    public async Task Only_a_signer_whose_turn_it_is_may_take_the_turn()
    {
        var id = await CreateAsync(submit: true);

        Assert.Equal(ErrorType.Conflict, (await World.As(World.SignerA2).SendAsync(new BeginSigningTurnCommand(id))).Failure());
        Assert.Equal(ErrorType.Conflict, (await World.As(World.AuthorA).SendAsync(new BeginSigningTurnCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await World.As(World.SignerA, permissions: new HashSet<string> { "documents.view" }).SendAsync(new BeginSigningTurnCommand(id))).Failure());
    }

    [Fact]
    public async Task Giving_up_a_turn_one_does_not_hold_changes_nothing()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        (await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).Ok();

        Assert.True((await World.As(World.SignerA2).SendAsync(new EndSigningTurnCommand(id))).IsSuccess);

        // A document that is not there (or not one's own to sign) is not found, as when opening it.
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new EndSigningTurnCommand(Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.Conflict, (await World.As(World.SignerA2).SendAsync(new BeginSigningTurnCommand(id))).Failure());
    }

    [Fact]
    public async Task A_sequential_route_is_signed_in_order_and_the_author_hears_when_it_is_complete()
    {
        var id = await CreateAsync(submit: true);

        Assert.Equal(ErrorType.Conflict, (await SignAsync(World.SignerA2, id)).Failure());
        var first = (await SignAsync(World.SignerA, id)).Ok();
        Assert.Contains(World.NotificationEvents.Received, r => r.UserId == World.SignerA2.Id && r.Notification.Kind == NotificationKind.DocumentToSign);

        var session = (await World.As(World.SignerA2).SendAsync(new BeginSigningTurnCommand(id))).Ok();
        Assert.Equal(first, session.BaseSignatureId);
        Assert.Equal(1, session.SignatureCount);
        Assert.Equal(new SignatureProfileDto(SignatureFormat.CAdES, SignaturePackaging.Detached, "XL-CSK"), session.Profile);

        (await SignAsync(World.SignerA2, id)).Ok();

        var document = await GetAsync(World.AuthorA, id);
        Assert.Equal(DocumentStatus.Signed, document.Status);
        Assert.NotNull(document.CompletedAt);
        Assert.All(document.Participants(), static s => Assert.Equal(SignerStatus.Signed, s.Status));
        Assert.Equal(2, document.Signatures.Count);
        Assert.NotNull(document.CombinedSignatureId);
        Assert.Contains(World.NotificationEvents.Received, r => r.UserId == World.AuthorA.Id && r.Notification.Kind == NotificationKind.DocumentSigned);
        Assert.Equal(2, World.Audit.Actions().Count(static a => a == AuditActions.DocumentSigned));
        Assert.Equal(2, World.Files.In("signatures").Count);
    }

    [Fact]
    public async Task The_certificate_is_taken_from_the_signature_file_not_from_the_browser()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);

        (await SignAsync(World.SignerA, id, serials: ["REAL-SERIAL"])).Ok();

        var signature = Assert.Single((await GetAsync(World.AuthorA, id)).Signatures);
        Assert.Equal("REAL-SERIAL", signature.Certificate.SerialNumber);
    }

    [Fact]
    public async Task A_cumulative_signature_must_be_the_previous_version_plus_exactly_one_signature()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        (await SignAsync(World.SignerA, id)).Ok();

        var alone = await SignAsync(World.SignerA2, id, serials: [World.SignerA2.Email!]);
        var twoNew = await SignAsync(World.SignerA2, id, serials: [World.SignerA.Email!, "X", World.SignerA2.Email!]);

        Assert.Equal(ErrorType.Validation, alone.Failure());
        Assert.Equal(ErrorType.Validation, twoNew.Failure());
        Assert.Single(World.Files.In("signatures"));
        Assert.Equal(DocumentStatus.InSigning, (await GetAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task A_signature_on_an_unknown_previous_version_is_refused()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        (await SignAsync(World.SignerA, id)).Ok();

        var stale = await SignAsync(World.SignerA2, id, baseSignatureId: Guid.NewGuid());

        Assert.Equal(ErrorType.Conflict, stale.Failure());
    }

    [Fact]
    public async Task A_cumulative_signature_without_the_newest_version_asks_to_sign_it_again()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        (await SignAsync(World.SignerA, id)).Ok();

        // The browser did not know about the first signature: a new chain would drop it.
        var bytes = DocumentWorld.ScriptedSignatureVerifier.File(World.SignerA2.Email!);
        var result = await World.As(World.SignerA2).SendAsync(new AddSignatureCommand(
            id,
            SignatureFormat.CAdES,
            SignaturePackaging.Detached,
            SignatureChain.CadesLongTermCa,
            KeyMediaType.File,
            new FileUpload(new MemoryStream(bytes), "s.p7s", "application/pkcs7-signature", bytes.Length),
            null));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Empty(World.Files.In("signatures").Skip(1));
    }

    [Fact]
    public async Task A_route_whose_author_chose_no_signature_signs_a_pdf_with_enveloped_PAdES_at_B_LT()
    {
        var id = (await World.As(World.AuthorA).SendAsync(Create([World.SignerA]) with { Signature = SignatureChoiceDto.Default })).Ok();

        Assert.Equal(new SignatureProfileDto(SignatureFormat.PAdES, SignaturePackaging.Enveloped, SignatureChain.DefaultLevel), (await GetAsync(World.AuthorA, id)).Signature);

        // Any other file gets CAdES at CAdES-X Long with the full data of the CA, as Дія offers it.
        var docx = (await World.As(World.AuthorA).SendAsync(Create([World.SignerA], file: Upload("order.docx", "PK\u0003\u0004docx")) with { Signature = SignatureChoiceDto.Default })).Ok();
        Assert.Equal(new SignatureProfileDto(SignatureFormat.CAdES, SignaturePackaging.Enveloped, SignatureChain.CadesLongTermCa), (await GetAsync(World.AuthorA, docx)).Signature);
    }

    [Fact]
    public async Task Every_signer_signs_in_the_format_the_author_chose_for_the_route()
    {
        var id = await CreateAsync(submit: true, parallel: true, format: SignatureFormat.AsicE);
        Assert.Equal(new SignatureProfileDto(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LT"), (await GetAsync(World.SignerA, id)).Signature);

        Assert.Equal(ErrorType.Validation, (await SignAsync(World.SignerA, id)).Failure());
        (await SignAsync(World.SignerA, id, SignatureFormat.AsicE)).Ok();
        (await SignAsync(World.SignerA2, id, SignatureFormat.AsicE)).Ok();
        Assert.Equal(DocumentStatus.Signed, (await GetAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task A_document_for_the_EU_says_so_everywhere_and_asks_the_verifier_for_it()
    {
        var command = Create([World.SignerA], submit: true, file: Upload("order.docx", "PK\u0003\u0004docx")) with { Signature = new SignatureChoiceDto(null, null, null, true) };
        var id = (await World.As(World.AuthorA).SendAsync(command)).Ok();
        var expected = new SignatureProfileDto(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LT", International: true);

        Assert.Equal(expected, (await GetAsync(World.AuthorA, id)).Signature);
        Assert.True((await World.As(World.AuthorA).SendAsync(new GetDocumentVerificationQuery(id))).Ok().International);
        Assert.Equal(expected, (await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).Ok().Profile);
        (await SignAsync(World.SignerA, id, SignatureFormat.AsicE)).Ok();
        Assert.True(World.Verifier.Last?.International);

        // Any other document asks for nothing of the kind.
        var usual = await CreateAsync(submit: true, signers: [World.SignerA]);
        Assert.False((await GetAsync(World.AuthorA, usual)).Signature.International);
        (await SignAsync(World.SignerA, usual)).Ok();
        Assert.False(World.Verifier.Last?.International);
    }

    [Fact]
    public async Task A_route_offers_only_formats_that_gather_every_signature_in_one_file()
    {
        var xades = await World.As(World.AuthorA).SendAsync(Create([World.SignerA], format: SignatureFormat.XAdES));
        var docx = await World.As(World.AuthorA).SendAsync(Create([World.SignerA], file: Upload("order.docx", "PK\u0003\u0004docx"), format: SignatureFormat.PAdES));
        var level = await World.As(World.AuthorA).SendAsync(Create([World.SignerA]) with { Signature = Cades with { Level = "B-X" } });
        var baseline = await World.As(World.AuthorA).SendAsync(Create([World.SignerA]) with { Signature = Cades with { Level = "B-LT" } });

        Assert.Equal(ErrorType.Validation, xades.Failure());
        Assert.Equal(ErrorType.Validation, docx.Failure());
        Assert.Equal(ErrorType.Validation, level.Failure());
        Assert.Equal(ErrorType.Validation, baseline.Failure());
        Assert.Empty(World.Db.Documents);
    }

    [Fact]
    public async Task Another_format_for_a_corrected_route_annuls_the_chain_and_another_level_keeps_it()
    {
        var id = await CreateAsync(submit: true);
        (await SignAsync(World.SignerA, id)).Ok();
        await World.As(World.SignerA2).SendAsync(new RejectDocumentCommand(id, "Інший рівень"));
        async Task<UpdateDocumentCommand> UpdateAsync(SignatureChoiceDto profile)
            => new(id, await RevisionAsync(id), "Наказ про відпустки", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id, World.SignerA2.Id), profile, false, null);

        Assert.True((await World.As(World.AuthorA).SendAsync(await UpdateAsync(Cades with { Level = "T" }))).IsSuccess);
        var kept = await GetAsync(World.AuthorA, id);
        Assert.Single(kept.Signatures);
        Assert.Equal("T", kept.Signature.Level);

        Assert.True((await World.As(World.AuthorA).SendAsync(await UpdateAsync(Profile(SignatureFormat.PAdES)))).IsSuccess);
        var changed = await GetAsync(World.AuthorA, id);
        Assert.Empty(changed.Signatures);
        Assert.Equal(AnnulmentReason.FormatChanged, Assert.Single(changed.AnnulledSignatures).Reason);
    }

    [Fact]
    public async Task PAdES_is_offered_only_for_PDF_documents_and_appends_to_the_signed_PDF()
    {
        var pdf = await CreateAsync(submit: true, parallel: true, format: SignatureFormat.PAdES);
        (await SignAsync(World.SignerA, pdf, SignatureFormat.PAdES)).Ok();

        // The next PDF must start with the previous signed PDF byte for byte (an incremental update).
        Assert.Equal(ErrorType.Validation, (await SignAsync(World.SignerA2, pdf, SignatureFormat.PAdES, serials: ["Z", World.SignerA2.Email!])).Failure());
        (await SignAsync(World.SignerA2, pdf, SignatureFormat.PAdES)).Ok();
        Assert.Equal(DocumentStatus.Signed, (await GetAsync(World.AuthorA, pdf)).Status);
    }

    [Fact]
    public async Task A_signature_file_must_have_a_sensible_size_and_the_signer_must_hold_the_permission()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        var empty = new AddSignatureCommand(
            id,
            SignatureFormat.CAdES,
            SignaturePackaging.Detached,
            null,
            KeyMediaType.File,
            new FileUpload(new MemoryStream(), "s.p7s", "application/pkcs7-signature", 0),
            null);

        Assert.Equal(ErrorType.Validation, (await World.As(World.SignerA).SendAsync(empty)).Failure());
        Assert.Equal(ErrorType.Validation, (await World.As(World.SignerA).SendAsync(empty with { Signature = new FileUpload(new MemoryStream([1]), "s", "x", (40L * 1024 * 1024) + 1) })).Failure());
        Assert.Equal(ErrorType.Forbidden, (await World.As(World.SignerA, permissions: new HashSet<string> { "documents.view" }).SendAsync(empty)).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(empty with { DocumentId = Guid.NewGuid(), Signature = Upload("s.p7s", "SIG:1") })).Failure());
    }

    [Fact]
    public async Task A_signature_without_a_readable_certificate_is_refused()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        var bytes = Encoding.UTF8.GetBytes("not a signature");

        var result = await World.As(World.SignerA).SendAsync(new AddSignatureCommand(
            id,
            SignatureFormat.CAdES,
            SignaturePackaging.Detached,
            SignatureChain.CadesLongTermCa,
            KeyMediaType.File,
            new FileUpload(new MemoryStream(bytes), "s.p7s", "application/pkcs7-signature", bytes.Length),
            null));

        Assert.Equal(ErrorType.Validation, result.Failure());
    }

    [Fact]
    public async Task Nobody_signs_without_a_taxpayer_number_on_the_card()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        var signer = World.World.Master.Users.Single(u => u.Id == World.SignerA.Id);
        signer.SetTaxNumber(null);
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        // The signing window learns it when it opens, before the key is read; a signature sent anyway is refused before
        // it is read or verified.
        var turn = await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id));
        Assert.Equal(ErrorType.Forbidden, turn.Failure());
        Assert.Equal("tax_number_required", turn.Error!.Code);
        Assert.Contains("РНОКПП", turn.Error.Message, StringComparison.Ordinal);
        var signed = await SignAsync(World.SignerA, id);
        Assert.Equal("tax_number_required", signed.Error!.Code);
        Assert.Null(World.Verifier.Last);
        Assert.Empty((await GetAsync(World.AuthorA, id)).Signatures);

        // Once an administrator enters it, the signer takes the turn but signs only after binding the number to the
        // account with their key (review R2-V01: the confirmation, TaxNumberConfirmationTests); then the check gets it.
        signer.SetTaxNumber("1234567899");
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.True((await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).IsSuccess);
        var unconfirmed = await SignAsync(World.SignerA, id);
        Assert.Equal(SignerTaxNumbers.UnconfirmedCode, unconfirmed.Error!.Code);
        Assert.Null(World.Verifier.Last);

        World.SetTaxNumber(World.SignerA, "1234567899", confirmed: true);
        (await SignAsync(World.SignerA, id)).Ok();
        Assert.Equal("1234567899", World.Verifier.Last!.TaxNumber);
    }

    [Fact]
    public async Task Only_the_account_that_confirmed_its_number_signs_under_it()
    {
        // Review R2-Q01/R2-V01: an administrator may enter a number another organization's account already has (they
        // must not learn whose it is); the owner bound it with their key, so the other account carrying it signs nothing,
        // and its refusal says only that its own number is unconfirmed — never whose it is. A signature binds nothing.
        var id = await CreateAsync(submit: true, parallel: true);
        var twin = World.World.Master.Users.Single(u => u.Id == World.SignerA2.Id);
        twin.SetTaxNumber(World.SignerA.TaxNumber);
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await SignAsync(World.SignerA, id)).Ok();
        Assert.Equal(DocumentWorld.Start, World.World.Master.Users.AsNoTracking().Single(u => u.Id == World.SignerA.Id).TaxNumberConfirmedAt);

        var refused = await SignAsync(World.SignerA2, id);
        Assert.Equal(ErrorType.Conflict, refused.Failure());
        Assert.Equal(SignerTaxNumbers.UnconfirmedCode, refused.Error!.Code);
        Assert.Null(World.World.Master.Users.AsNoTracking().Single(u => u.Id == World.SignerA2.Id).TaxNumberConfirmedAt);
        Assert.Single((await GetAsync(World.AuthorA, id)).Signatures);

        // A number changed on the card is unbound until its owner confirms it again.
        var owner = World.World.Master.Users.Single(u => u.Id == World.SignerA.Id);
        owner.SetTaxNumber("1234567899");
        Assert.Null(owner.TaxNumberConfirmedAt);
    }

    [Fact]
    public async Task The_signing_time_lies_within_the_turn_and_the_number_on_the_card_goes_to_the_check()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        World.SetTaxNumber(World.SignerA, "1234567899", confirmed: true);

        // Days after the submission the time a signature names may still lie only within the signing turn.
        World.Clock.Now += TimeSpan.FromDays(3);
        (await SignAsync(World.SignerA, id)).Ok();

        var evidence = World.Verifier.Last!;
        Assert.Equal("1234567899", evidence.TaxNumber);
        Assert.Equal(World.Clock.Now - SignatureChain.TurnDuration - TimeSpan.FromMinutes(10), evidence.NotBefore);
        Assert.Equal(World.Clock.Now + TimeSpan.FromMinutes(10), evidence.NotAfter);
    }

    [Fact]
    public async Task The_certificate_and_the_signing_time_come_from_the_verified_signature()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        World.Verifier.Check = SignatureCheck.Library;
        (await SignAsync(World.SignerA, id)).Ok();

        // The verifier saw the registered document and the taxpayer number of the signer's account.
        var evidence = World.Verifier.Last!;
        Assert.Equal(World.SignerA.TaxNumber, evidence.TaxNumber);
        Assert.True(evidence.Document.Length > 0);
        Assert.Null(evidence.Previous);

        var signature = Assert.Single((await GetAsync(World.AuthorA, id)).Signatures);
        Assert.Equal(World.SignerA.Email, signature.Certificate.SerialNumber);
        Assert.Equal(DocumentWorld.Start, signature.SignedAt);
        Assert.Equal(SignatureCheck.Library, signature.Check);
    }

    [Fact]
    public async Task A_signature_the_server_refuses_is_neither_stored_nor_counted()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        World.Verifier.Refusal = Error.Validation("Сертифікат видав надавач, якого немає в Довірчому списку. Підпишіть ключем кваліфікованого надавача електронних довірчих послуг.", "certificate_untrusted");

        var result = await SignAsync(World.SignerA, id);

        Assert.Equal("certificate_untrusted", Assert.IsType<Error>(result.Error).Code);
        Assert.Empty(World.Files.In("signatures"));
        Assert.Empty((await GetAsync(World.AuthorA, id)).Signatures);
    }

    [Fact]
    public async Task A_file_replaced_while_the_signature_is_verified_refuses_the_signature()
    {
        // Audit SIG-01: the signature was verified against the file read before, and the save after the lost race put it
        // under the file the author had uploaded meanwhile.
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        World.Verifier.Meanwhile = () => ChangeMeanwhileAsync(id, Upload("v2.pdf", "%PDF-1.4 another order"));

        var refused = await SignAsync(World.SignerA, id);

        Assert.Equal(ErrorType.Conflict, refused.Failure());
        Assert.Equal(AddSignatureHandler.DocumentChangedCode, refused.Error?.Code);
        await using var check = World.OpenContext();
        Assert.Empty(await check.Set<DocumentSignature>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Empty(World.Files.In("signatures"));
        Assert.DoesNotContain(AuditActions.DocumentSigned, World.Audit.Actions());
    }

    [Fact]
    public async Task A_description_changed_while_the_signature_is_verified_keeps_the_signature()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        World.Verifier.Meanwhile = () => ChangeMeanwhileAsync(id, null);

        (await SignAsync(World.SignerA, id)).Ok();

        await using var check = World.OpenContext();
        var document = await check.Documents.AsNoTracking().Include(static d => d.Signatures).SingleAsync(d => d.Id == id, TestContext.Current.CancellationToken);
        Assert.Equal("Уточнений опис", document.Description);
        Assert.Equal(document.File.Sha256, Assert.Single(document.Signatures).SignedFileSha256);
    }

    [Fact]
    public async Task A_number_unbound_while_the_signature_is_verified_refuses_the_signature()
    {
        // The race over the document makes the handler look at everything again, the signer's number too.
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        World.Verifier.Meanwhile = async () =>
        {
            await ChangeMeanwhileAsync(id, null);
            World.SetTaxNumber(World.SignerA, World.SignerA.TaxNumber!, confirmed: false);
        };

        var refused = await SignAsync(World.SignerA, id);

        Assert.Equal(SignerTaxNumbers.UnconfirmedCode, refused.Error?.Code);
        Assert.Empty(World.Files.In("signatures"));
    }

    [Fact]
    public async Task A_document_is_not_withdrawn_while_a_signer_holds_the_turn()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        (await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).Ok();

        var refused = await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft));
        Assert.Equal(ErrorType.Conflict, refused.Failure());
        Assert.Equal("signing_turn", refused.Error?.Code);
        Assert.Equal(DocumentStatus.InSigning, (await GetAsync(World.AuthorA, id)).Status);

        // The signing window was closed without giving the turn back: it ends by itself.
        World.Clock.Now += SignatureChain.TurnDuration + TimeSpan.FromSeconds(1);
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);
    }

    [Fact]
    public async Task The_turn_is_asked_about_before_the_signature_is_read()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        (await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).Ok();

        var waiting = await SignAsync(World.SignerA2, id);

        Assert.Equal("signing_turn", waiting.Error?.Code);
        Assert.Null(World.Verifier.Last);
        Assert.Empty(World.Files.In("signatures"));
    }

    [Fact]
    public async Task A_signature_that_gets_no_turn_of_the_lane_is_refused_for_now_with_nothing_read()
    {
        // Audit RATE-02: a bounded number of signatures is read into memory and verified at once.
        World.Signing.DocumentSignatures.ConcurrentChecks = 1;
        World.Signing.DocumentSignatures.CheckWaitSeconds = 1;
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        var checks = World.As(World.SignerA).Get<DocumentSignatureChecks>();
        var bytes = DocumentWorld.ScriptedSignatureVerifier.File(World.SignerA.Email!);
        await using var content = new MemoryStream(bytes);
        var command = new AddSignatureCommand(
            id, SignatureFormat.CAdES, SignaturePackaging.Detached, SignatureChain.CadesLongTermCa, KeyMediaType.File, new FileUpload(content, "s.p7s", "application/pkcs7-signature", bytes.Length), null);

        using (var turn = await checks.EnterAsync(TestContext.Current.CancellationToken))
        {
            Assert.NotNull(turn);
            var busy = await World.As(World.SignerA).SendAsync(command);
            Assert.Equal(ErrorType.Unavailable, busy.Failure());
            Assert.Equal(SigningLane.BusyCode, busy.Error?.Code);
            Assert.Null(World.Verifier.Last);
            Assert.Equal(0, content.Position);
        }

        Assert.True((await World.As(World.SignerA).SendAsync(command)).IsSuccess);
        Assert.Equal(1, checks.Free);
    }

    [Fact]
    public async Task The_level_kept_is_the_one_the_server_found_in_the_signature()
    {
        var id = await CreateAsync(submit: true, format: SignatureFormat.AsicE, signers: [World.SignerA]);
        World.Verifier.Level = "B-LTA";

        (await SignAsync(World.SignerA, id, SignatureFormat.AsicE)).Ok();

        Assert.Equal("B-LT", World.Verifier.Last!.Level);
        Assert.Equal("B-LTA", Assert.Single((await GetAsync(World.AuthorA, id)).Signatures).Level);
    }

    [Fact]
    public async Task A_signer_declines_with_a_reason_and_the_author_hears_it()
    {
        var id = await CreateAsync(submit: true);

        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerS).SendAsync(new RejectDocumentCommand(id, "Не бачу"))).Failure());
        Assert.Equal(ErrorType.Validation, (await World.As(World.SignerA2).SendAsync(new RejectDocumentCommand(id, "Не моя черга"))).Failure());
        Assert.Equal(ErrorType.Validation, (await World.As(World.SignerA).SendAsync(new RejectDocumentCommand(id, " "))).Failure());
        Assert.True((await World.As(World.SignerA).SendAsync(new RejectDocumentCommand(id, "Невірні дати"))).IsSuccess);

        var document = await GetAsync(World.AuthorA, id);
        Assert.Equal(DocumentStatus.Rejected, document.Status);
        Assert.Equal("Невірні дати", document.Participants().Single(s => s.UserId == World.SignerA.Id).Comment);
        var told = Assert.Single(World.NotificationEvents.Received, r => r.Notification.Kind == NotificationKind.DocumentRejected);
        Assert.Equal(World.AuthorA.Id, told.UserId);
        Assert.Equal("Невірні дати", told.Notification.Preview);
        Assert.Contains(AuditActions.DocumentRejected, World.Audit.Actions());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(new RejectDocumentCommand(Guid.NewGuid(), "x"))).Failure());
    }

    [Fact]
    public async Task A_corrected_document_goes_to_signing_again_and_earlier_signatures_on_the_same_file_stay()
    {
        var id = await CreateAsync(submit: true);
        (await SignAsync(World.SignerA, id)).Ok();
        await World.As(World.SignerA2).SendAsync(new RejectDocumentCommand(id, "Додайте додаток"));

        var resend = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ про відпустки", "З додатком", BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id, World.SignerA2.Id), Cades, true, null));

        Assert.True(resend.IsSuccess);
        var document = await GetAsync(World.AuthorA, id);
        Assert.Equal(DocumentStatus.InSigning, document.Status);
        Assert.Equal(SignerStatus.Signed, document.Participants().Single(s => s.UserId == World.SignerA.Id).Status);
        Assert.Equal(SignerStatus.Pending, document.Participants().Single(s => s.UserId == World.SignerA2.Id).Status);
    }

    [Fact]
    public async Task A_new_file_for_a_declined_document_annuls_its_signatures_and_keeps_what_was_signed()
    {
        var id = await CreateAsync(submit: true);
        (await SignAsync(World.SignerA, id)).Ok();
        var signatureKey = World.Files.In("signatures").Single();
        var signedVersionKey = World.Files.In("documents").Single();
        await World.As(World.SignerA2).SendAsync(new RejectDocumentCommand(id, "Новий файл"));

        var result = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ про відпустки", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id, World.SignerA2.Id), Cades, false, Upload("v2.pdf", "%PDF-1.4 v2")));

        Assert.True(result.IsSuccess);
        var document = await GetAsync(World.AuthorA, id);
        Assert.Empty(document.Signatures);
        var annulled = Assert.Single(document.AnnulledSignatures);
        Assert.Equal((World.SignerA.Id, AnnulmentReason.FileReplaced, "order.pdf"), (annulled.UserId, annulled.Reason, annulled.SignedFileName));
        Assert.DoesNotContain(signatureKey, World.Files.Deleted);
        Assert.DoesNotContain(signedVersionKey, World.Files.Deleted);
        Assert.Contains(World.Audit.Entries, e => e.Action == AuditActions.DocumentUpdated && e.Details!.Contains("анульовано підписів: 1", StringComparison.Ordinal));

        // What was signed stays downloadable for those who see the document, and for nobody else.
        var version = (await World.As(World.SignerA2).SendAsync(new GetAnnulledSignatureFileQuery(id, annulled.Id, SignedVersion: true))).Ok();
        using (var reader = new StreamReader(version.Content))
        {
            Assert.Equal("%PDF-1.4 document", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
        }

        var signature = (await World.As(World.AuthorA).SendAsync(new GetAnnulledSignatureFileQuery(id, annulled.Id, SignedVersion: false))).Ok();
        await signature.Content.DisposeAsync();
        Assert.EndsWith(".p7s", signature.FileName, StringComparison.Ordinal);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new GetAnnulledSignatureFileQuery(id, annulled.Id, SignedVersion: true))).Failure());
    }

    [Fact]
    public async Task Taking_a_signer_off_the_route_annuls_the_signature_and_the_draft_keeps_it_archived_instead_of_deleted()
    {
        var id = await CreateAsync(submit: true, parallel: true);
        (await SignAsync(World.SignerA, id)).Ok();
        await World.As(World.SignerA2).SendAsync(new RejectDocumentCommand(id, "Без підписанта A"));

        Assert.True((await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ про відпустки", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Parallel(World.SignerA2.Id), Cades, false, null))).IsSuccess);

        var annulled = Assert.Single((await GetAsync(World.AuthorA, id)).AnnulledSignatures);
        Assert.Equal(AnnulmentReason.RouteChanged, annulled.Reason);
        Assert.Empty(World.Files.Deleted);

        // Deleting the draft would erase the evidence of what SignerA signed (review M7): it is archived instead.
        var actions = (await GetAsync(World.AuthorA, id)).Actions;
        Assert.False(actions.CanDelete);
        Assert.True(actions.CanArchive);
        Assert.Equal(ErrorType.Validation, (await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).Failure());
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Archived))).IsSuccess);

        Assert.Empty(World.Files.Deleted);
        Assert.Single((await GetAsync(World.AuthorA, id)).AnnulledSignatures);
    }

    [Fact]
    public async Task A_refusal_of_a_signer_taken_off_the_route_stays_on_the_card_and_the_document_signed_by_the_others()
    {
        // Audit OBJ-10: the author could take whoever refused off the route and the card showed a document all had signed.
        var id = await CreateAsync(submit: true);
        await World.As(World.SignerA).SendAsync(new RejectDocumentCommand(id, "Невірні дати"));

        Assert.True((await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ про відпустки", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA2.Id), Cades, true, null))).IsSuccess);
        (await SignAsync(World.SignerA2, id)).Ok();

        var document = await GetAsync(World.SignerA2, id);
        Assert.Equal(DocumentStatus.Signed, document.Status);
        var refusal = Assert.Single(document.Refusals);
        Assert.Equal((World.SignerA.Id, World.SignerA.FullName, "Невірні дати"), (refusal.UserId, refusal.FullName, refusal.Reason));
    }

    [Fact]
    public async Task A_document_sent_again_and_again_is_stopped_before_anyone_is_told()
    {
        // Audit RATE-05: withdrawing and sending again told every signer each time.
        var id = await CreateAsync(submit: false);
        var author = World.As(World.AuthorA);
        for (var i = 0; i < new DocumentRateLimitOptions().DocumentSubmissions; i++)
        {
            Assert.True((await author.SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.InSigning))).IsSuccess);
            Assert.True((await author.SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);
        }

        var told = World.NotificationEvents.Received.Count;
        var refused = await author.SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.InSigning));
        Assert.Equal((ErrorType.TooManyRequests, "too_many_requests"), (refused.Failure(), refused.Error?.Code));
        Assert.Equal(DocumentStatus.Draft, (await GetAsync(World.AuthorA, id)).Status);
        Assert.Equal(told, World.NotificationEvents.Received.Count);

        // The edit form counts alike, saving the draft and another document go on.
        var update = new UpdateDocumentCommand(id, await RevisionAsync(id), "Наказ про відпустки", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, true, null);
        Assert.Equal(ErrorType.TooManyRequests, (await author.SendAsync(update)).Failure());
        Assert.True((await author.SendAsync(update with { Submit = false })).IsSuccess);
        Assert.True((await author.SendAsync(new ChangeDocumentStatusCommand(await CreateAsync(submit: false), DocumentStatus.InSigning))).IsSuccess);
    }

    [Fact]
    public async Task Documents_have_a_quota_of_their_own_but_keep_going_on_a_disk_with_only_the_reserve_left()
    {
        // Audit RATE-01: attachments fill the disk first; documents and signatures still have the reserve.
        World.World.Space.IsLow = true;
        var id = await CreateAsync(submit: true);
        (await SignAsync(World.SignerA, id)).Ok();
        World.StorageQuotas.DocumentsPersonMegabytes = 0;
        var stored = World.Files.Stored.Count;

        var refused = await World.As(World.AuthorA).SendAsync(Create([World.SignerA], submit: false));

        Assert.Equal(StorageQuota.ErrorCode, refused.Error?.Code);
        Assert.Equal(stored, World.Files.Stored.Count);
    }

    [Fact]
    public async Task Opening_a_document_reads_the_notifications_about_it()
    {
        var id = await CreateAsync(submit: true);
        Assert.Equal(1, await World.As(World.SignerA).SendAsync(new CountUnreadNotificationsQuery()));

        var document = await GetAsync(World.SignerA, id);

        Assert.True(document.Actions.CanSign);
        Assert.True(document.Actions.CanReject);
        Assert.Equal(0, await World.As(World.SignerA).SendAsync(new CountUnreadNotificationsQuery()));
    }

    [Fact]
    public async Task Signing_reads_the_signers_own_notification_about_the_document()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);

        (await SignAsync(World.SignerA, id)).Ok();

        Assert.Equal(0, await World.As(World.SignerA).SendAsync(new CountUnreadNotificationsQuery()));
    }

    [Fact]
    public async Task Signature_files_are_downloaded_only_by_those_who_see_the_document()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        var signatureId = (await SignAsync(World.SignerA, id)).Ok();

        var file = (await World.As(World.AuthorA).SendAsync(new GetSignatureFileQuery(id, signatureId))).Ok();
        using var reader = new StreamReader(file.Content);
        Assert.StartsWith("SIG:", await reader.ReadToEndAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.EndsWith(".p7s", file.FileName, StringComparison.Ordinal);

        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new GetSignatureFileQuery(id, signatureId))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.AuthorA).SendAsync(new GetSignatureFileQuery(id, Guid.NewGuid()))).Failure());
    }

    /// <summary>
    /// Changes the document in a request of its own, past the rules that keep an author from it (another server, an
    /// earlier version): its description and, optionally, its file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="file">The new file, or <see langword="null"/> to keep the one it has.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    private async Task ChangeMeanwhileAsync(Guid id, FileUpload? file)
    {
        await using var other = World.OpenContext();
        var document = await other.Documents.SingleAsync(d => d.Id == id, TestContext.Current.CancellationToken);
        other.Entry(document).Property(static d => d.Description).CurrentValue = "Уточнений опис";
        if (file is not null)
        {
            var blob = await World.Files.SaveAsync(file.Content, "documents", file.Length, TestContext.Current.CancellationToken);
            other.Entry(document).ComplexProperty(static d => d.File).CurrentValue = new StoredFile(file.FileName, "application/pdf", blob.Size, blob.Sha256, blob.StorageKey);
        }

        await other.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Lets saves go on only once a number of them arrived (each from its own request), so their reads came first.
    /// </summary>
    /// <param name="parties">The saves to wait for.</param>
    private sealed class SaveGate(int parties)
    {
        /// <summary>
        /// Completes when every party arrived.
        /// </summary>
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// The parties that arrived or left without a save.
        /// </summary>
        private int _done;

        /// <summary>
        /// Arrives and waits for the others.
        /// </summary>
        /// <returns>A task that completes when every party arrived or left.</returns>
        public Task ArriveAsync()
        {
            Count();

            // Generous: on a loaded machine (a full run beside other work) a party may take long to reach its save, and a
            // party that ends without one releases the gate at once (Leave), so this limit only catches a real hang.
            return _all.Task.WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        /// <summary>
        /// Leaves without a save (the party's request ended before it saved): the others need not wait for it, and the
        /// test then sees that request's own answer instead of a timeout of the gate.
        /// </summary>
        public void Leave() => Count();

        /// <summary>
        /// Counts a party and opens the gate after the last one.
        /// </summary>
        private void Count()
        {
            if (Interlocked.Increment(ref _done) == parties)
            {
                _all.TrySetResult();
            }
        }
    }

    /// <summary>
    /// Holds the first save of a context at the gate.
    /// </summary>
    /// <param name="gate">The gate.</param>
    private sealed class MeetBeforeSaving(SaveGate gate) : SaveChangesInterceptor
    {
        /// <summary>
        /// Whether the first save went through the gate.
        /// </summary>
        private bool _met;

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!_met)
            {
                _met = true;
                await gate.ArriveAsync();
            }

            return result;
        }

        /// <summary>
        /// Runs a party's request; if it ends before its first save, the party leaves the gate.
        /// </summary>
        /// <typeparam name="T">The request's result.</typeparam>
        /// <param name="request">The request.</param>
        /// <returns>Its result.</returns>
        public async Task<T> AttendAsync<T>(Func<Task<T>> request)
        {
            try
            {
                return await request();
            }
            finally
            {
                if (!_met)
                {
                    _met = true;
                    gate.Leave();
                }
            }
        }
    }
}
