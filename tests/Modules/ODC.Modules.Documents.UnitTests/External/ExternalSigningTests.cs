using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Commands.StartAnnulment;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Commands.AddExternalSignature;
using ODC.Modules.Documents.Documents.External.Commands.ExternalSigningTurn;
using ODC.Modules.Documents.Documents.External.Commands.IdentifyExternalSigner;
using ODC.Modules.Documents.Documents.External.Commands.IssueExternalChallenge;
using ODC.Modules.Documents.Documents.External.Commands.RefuseExternalDocument;
using ODC.Modules.Documents.Documents.External.Commands.ResendInvitation;
using ODC.Modules.Documents.Documents.External.Commands.RevokeInvitation;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Queries.DownloadExternalFile;
using ODC.Modules.Documents.Documents.External.Queries.GetExternalDocument;
using ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.External;

/// <summary>
/// The signing without an account through the real pipeline: from the letter to the signature, and every way an invitation
/// stops opening its document.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ExternalSigningTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The address of the invited person.
    /// </summary>
    private const string Email = "partner@example.com";

    /// <summary>
    /// The taxpayer number the author names.
    /// </summary>
    private const string TaxNumber = "3000011113";

    /// <summary>
    /// The serial number of the person's certificate (the scripted verifier takes it from the signature).
    /// </summary>
    private const string Key = "KEY-1";

    /// <summary>
    /// The invited person.
    /// </summary>
    private static readonly Invitee Partner = new("Партнер Павло", Email, TaxNumber, null);

    [Fact]
    public async Task An_invited_person_proves_who_they_are_and_signs()
    {
        var id = await SendAsync();
        await EnterAsync(LetterCode());

        // Until the key is shown, nothing of the document is told.
        Assert.Equal(new ExternalVisitDto(ExternalStage.Identification, World.World.A.Name, true, false, false), (await Stranger().SendAsync(new GetExternalVisitQuery())).Ok());
        Assert.Equal(ExternalDesk.UnprovenCode, (await Stranger().SendAsync(new GetExternalDocumentQuery())).Error?.Code);
        Assert.Equal(ExternalDesk.UnprovenCode, (await Stranger().SendAsync(new DownloadExternalFileQuery(ExternalFileKind.Document))).Error?.Code);
        Assert.Equal(ExternalDesk.UnprovenCode, (await Stranger().SendAsync(new BeginExternalTurnCommand())).Error?.Code);

        await ProveAsync();
        Assert.Equal(new ExpectedSigner(TaxNumber, null), World.Verifier.Last?.Invited);
        Assert.True(World.Verifier.Last is { Enveloped: true, AtReceipt: true });

        var document = (await Stranger().SendAsync(new GetExternalDocumentQuery())).Ok();
        Assert.True(document.CanAct);
        Assert.Equal((Partner.Name, "Наказ про відпустки", 0), (document.SignerName, document.Title, document.SignatureCount));

        await SignAsInvitedAsync();

        // The very certificate of the proof is asked for, and the row names a person, no account.
        Assert.Equal(new ExpectedSigner(TaxNumber, null, "КНЕДП «Тест»", Key), World.Verifier.Last?.Invited);
        var card = (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok();
        Assert.Equal(DocumentStatus.Signed, card.Status);
        var signature = await World.Db.Set<DocumentSignature>().AsNoTracking().SingleAsync(Token);
        Assert.Equal(((Guid?)null, $"Підписант {Key}"), (signature.UserId, signature.InvitedName));

        // The result stays for some days after it, then nothing.
        var signed = (await Stranger().SendAsync(new GetExternalDocumentQuery())).Ok();
        Assert.False(signed.CanAct);
        Assert.NotNull(signed.SignedAt);
        await using ((await Stranger().SendAsync(new DownloadExternalFileQuery(ExternalFileKind.Signed))).Ok().File.Content)
        {
            Pass(TimeSpan.FromDays(World.ExternalSigning.AccessAfterDecisionDays));
        }

        Assert.Equal(ExternalDesk.UnavailableCode, (await Stranger().SendAsync(new GetExternalDocumentQuery())).Error?.Code);
        string[] trail = [AuditActions.ExternalInvited, AuditActions.ExternalIdentified, AuditActions.ExternalOpened, AuditActions.ExternalSigned];
        Assert.Equal(trail, World.Audit.Actions().Where(static a => a.StartsWith("documents.external-", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task An_invited_party_agrees_to_an_annulment_by_a_letter_of_its_own()
    {
        var id = await SendAsync();
        await EnterAsync(LetterCode());
        await ProveAsync();
        await SignAsInvitedAsync();
        var card = (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok();
        Assert.Contains(card.AnnulmentParties, static p => p is { Role: ParticipantRole.Sign, Position: null, PhotoId: null, FullName.Length: > 0 });

        var act = (await Member(World.AuthorA).SendAsync(new StartAnnulmentCommand(id, "Сторони домовилися інакше."))).Ok();
        await SettleAsync(act);
        await EnterAsync(LetterCode());
        await ProveAsync();
        await SignAsInvitedAsync();

        Assert.Equal(DocumentStatus.Signed, (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(act))).Ok().Status);
        Assert.Equal(DocumentStatus.Annulled, (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok().Status);
    }

    [Fact]
    public async Task The_letter_names_nothing_of_the_document_and_keeps_the_code_out_of_the_address()
    {
        await SendAsync();

        var letter = Assert.Single(World.World.Emails.Sent, static m => m.To == Email);
        Assert.DoesNotContain("відпустки", letter.Subject + letter.Text + letter.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"https://odc.test/sign#{LetterCode()}", letter.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("?", letter.Text[letter.Text.IndexOf("https://odc.test/sign#", StringComparison.Ordinal)..].Split('\n')[0], StringComparison.Ordinal);

        // The database keeps the hash alone once the letter is queued.
        var invitation = await InvitationAsync();
        Assert.Null(invitation.PendingCode);
        Assert.Equal(InvitationCode.Read(LetterCode())!.Hash, invitation.CodeHash);
    }

    [Fact]
    public async Task A_person_of_a_later_stage_is_invited_when_it_opens()
    {
        var id = (await Member(World.AuthorA).SendAsync(Create([], submit: true) with { Stages = [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Sign)), Invited()] })).Ok();
        await SettleAsync(id);
        Assert.DoesNotContain(World.World.Emails.Sent, static m => m.To == Email);

        (await SignAsync(World.SignerA, id)).Ok();
        await SettleAsync(id);

        Assert.Single(World.World.Emails.Sent, static m => m.To == Email);
    }

    [Fact]
    public async Task The_key_of_somebody_else_is_refused_alike_and_five_of_them_lock_the_invitation()
    {
        await SendAsync();
        await EnterAsync(LetterCode());
        World.Verifier.Refusal = Error.Validation("Інша особа", "certificate_other_person");

        for (var attempt = 1; attempt < 5; attempt++)
        {
            Assert.Equal(IdentifyExternalSignerHandler.OtherKeyCode, (await TryProveAsync()).Error?.Code);
        }

        Assert.Equal(IdentifyExternalSignerHandler.LockedCode, (await TryProveAsync()).Error?.Code);

        // The right key waits too, and the hour passes.
        World.Verifier.Refusal = null;
        Assert.Equal(IdentifyExternalSignerHandler.LockedCode, (await TryProveAsync()).Error?.Code);
        Assert.Equal(5, (await InvitationAsync()).FailedProofs);
        Assert.Contains(AuditActions.ExternalLocked, World.Audit.Actions());
        Pass(TimeSpan.FromMinutes(61));
        Assert.True((await TryProveAsync()).IsSuccess);
    }

    [Fact]
    public async Task A_failure_that_is_no_key_of_somebody_else_counts_nothing()
    {
        await SendAsync();
        await EnterAsync(LetterCode());
        World.Verifier.Refusal = Error.Validation("Прострочено", "certificate_expired");
        for (var attempt = 0; attempt < 6; attempt++)
        {
            Assert.Equal("certificate_expired", (await TryProveAsync()).Error?.Code);
        }

        World.Verifier.Refusal = null;
        Assert.True((await TryProveAsync()).IsSuccess);
        Assert.Equal(0, (await InvitationAsync()).FailedProofs);
    }

    [Fact]
    public async Task A_statement_proves_once_and_only_its_own_invitation()
    {
        await SendAsync();
        await EnterAsync(LetterCode());
        var statement = (await Stranger().SendAsync(new IssueExternalChallengeCommand())).Ok();
        var command = new IdentifyExternalSignerCommand(statement.Challenge, Signature());
        Assert.True((await Stranger().SendAsync(command)).IsSuccess);
        Assert.Equal(ExternalChallenges.InvalidCode, (await Stranger().SendAsync(command)).Error?.Code);

        var foreign = Stranger().Get<ExternalChallenges>().Issue(Guid.NewGuid(), "Інша організація").Token;
        Assert.Equal(ExternalChallenges.InvalidCode, (await Stranger().SendAsync(new IdentifyExternalSignerCommand(foreign, Signature()))).Error?.Code);

        var late = (await Stranger().SendAsync(new IssueExternalChallengeCommand())).Ok();
        Pass(ExternalChallenges.Lifetime);
        Assert.Equal(ExternalChallenges.InvalidCode, (await Stranger().SendAsync(new IdentifyExternalSignerCommand(late.Challenge, Signature()))).Error?.Code);
    }

    [Fact]
    public async Task A_new_letter_ends_the_former_code_and_the_visit_it_began()
    {
        var id = await SendAsync();
        var former = LetterCode();
        await EnterAsync(former);
        await ProveAsync();
        var invitation = (await InvitationAsync()).Id;

        Assert.True((await Member(World.AuthorA).SendAsync(new ResendInvitationCommand(id, invitation))).IsSuccess);

        Assert.Null(await FindAsync(former));
        Assert.Equal(ExternalDesk.UnavailableCode, (await Stranger().SendAsync(new GetExternalDocumentQuery())).Error?.Code);
        Assert.Equal(invitation, await FindAsync(LetterCode()));

        // Three letters a day.
        Assert.True((await Member(World.AuthorA).SendAsync(new ResendInvitationCommand(id, invitation))).IsSuccess);
        Assert.Equal(ExternalInvitations.LimitCode, (await Member(World.AuthorA).SendAsync(new ResendInvitationCommand(id, invitation))).Error?.Code);
    }

    [Fact]
    public async Task Only_the_author_sends_again_and_revokes()
    {
        var id = await SendAsync();
        var invitation = (await InvitationAsync()).Id;

        Assert.False((await Member(World.RegistrarA).SendAsync(new ResendInvitationCommand(id, invitation))).IsSuccess);
        Assert.False((await Member(World.RegistrarA).SendAsync(new RevokeInvitationCommand(id, invitation))).IsSuccess);
        Assert.Equal("not_found", (await Member(World.SignerS).SendAsync(new RevokeInvitationCommand(id, invitation))).Error?.Code);

        Assert.True((await Member(World.AuthorA).SendAsync(new RevokeInvitationCommand(id, invitation))).IsSuccess);
        Assert.Null(await FindAsync(LetterCode()));
        Assert.Equal(ExternalInvitationState.Revoked, (await InvitationAsync()).State);
    }

    [Theory]
    [InlineData("withdrawn")]
    [InlineData("changed")]
    [InlineData("expired")]
    [InlineData("off")]
    public async Task An_invitation_that_no_longer_stands_opens_nothing_at_once(string reason)
    {
        var id = await SendAsync();
        var code = LetterCode();
        await EnterAsync(code);
        await ProveAsync();
        switch (reason)
        {
            case "withdrawn":
                Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);
                break;
            case "changed":
                Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);
                Pass(TimeSpan.FromMinutes(1));
                var saved = await Member(World.AuthorA).SendAsync(new UpdateDocumentCommand(id, await RevisionAsync(id), "Інша назва", null, BuiltInDocumentTypes.Memo, World.World.AHr.Id, [Invited()], Cades, true, null));
                Assert.True(saved.IsSuccess, saved.Error?.Message);
                break;
            case "expired":
                Pass(TimeSpan.FromDays(World.ExternalSigning.InvitationDays));
                break;
            default:
                World.ExternalSigning.Enabled = false;
                break;
        }

        // Asked of the document itself: the reaction that ends the invitation may still be on its way.
        Assert.Null(await FindAsync(code));
        Assert.Equal(ExternalDesk.UnavailableCode, (await Stranger().SendAsync(new GetExternalDocumentQuery())).Error?.Code);
        Assert.Equal(ExternalDesk.UnavailableCode, (await Stranger().SendAsync(new BeginExternalTurnCommand())).Error?.Code);
        Assert.Equal(ExternalDesk.UnavailableCode, (await Stranger().SendAsync(new RefuseExternalDocumentCommand("Пізно"))).Error?.Code);
    }

    [Fact]
    public async Task Sent_again_the_document_invites_anew_and_ends_the_former_invitation()
    {
        var id = await SendAsync();
        var former = LetterCode();
        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Draft))).IsSuccess);
        await SettleAsync(id);
        Assert.Equal(ExternalInvitationState.Revoked, (await InvitationAsync()).State);
        Pass(TimeSpan.FromMinutes(1));

        Assert.True((await Member(World.AuthorA).SendAsync(await SendingAsync(id))).IsSuccess);
        await SettleAsync(id);

        Assert.Null(await FindAsync(former));
        Assert.NotNull(await FindAsync(LetterCode()));
        Assert.Equal(2, await World.Db.Set<ExternalInvitation>().CountAsync(Token));
    }

    [Fact]
    public async Task A_refusal_returns_the_document_and_ends_the_invitation()
    {
        var id = await SendAsync();
        await EnterAsync(LetterCode());
        await ProveAsync();

        Assert.True((await Stranger().SendAsync(new RefuseExternalDocumentCommand("Невірна сума"))).IsSuccess);

        Assert.Equal(DocumentStatus.Rejected, (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok().Status);
        Assert.Equal(ExternalInvitationState.Refused, (await InvitationAsync()).State);
        Assert.Equal(ExternalDesk.UnavailableCode, (await Stranger().SendAsync(new GetExternalDocumentQuery())).Error?.Code);
        Assert.Contains(AuditActions.ExternalRefused, World.Audit.Actions());
    }

    [Fact]
    public async Task A_signing_turn_of_a_member_is_respected_without_naming_them()
    {
        var stage = new RouteStage([new RouteParticipant(World.SignerA.Id, ParticipantRole.Sign), new RouteParticipant(Guid.Empty, ParticipantRole.Sign, Invitee: Partner)]);
        var id = (await Member(World.AuthorA).SendAsync(Create([], submit: true) with { Stages = [stage] })).Ok();
        await SettleAsync(id);
        await EnterAsync(LetterCode());
        await ProveAsync();
        var document = await World.Db.Documents.Include(static d => d.Signers).SingleAsync(d => d.Id == id, Token);
        document.BeginSigning(World.SignerA.Id, World.Clock.Now);
        await World.Db.SaveChangesAsync(Token);

        var refused = (await Stranger().SendAsync(new BeginExternalTurnCommand())).Error;

        Assert.Equal("signing_turn", refused?.Code);
        Assert.DoesNotContain("Бондар", refused!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_guest_invites_nobody_and_neither_does_anybody_while_it_is_off()
    {
        var command = Create([], submit: false) with { Stages = [Invited()] };
        Dated.ChangeTracker.Clear();
        var guest = World.As(World.AuthorA, Dated, OrganizationPermissions.Participant.Append(Permissions.Documents.Create).ToHashSet(StringComparer.Ordinal), OrganizationAccess.Guest);
        Assert.False((await guest.SendAsync(command)).IsSuccess);

        World.ExternalSigning.Enabled = false;
        Assert.Equal(ExternalInvitations.OffCode, (await Member(World.AuthorA).SendAsync(command)).Error?.Code);
    }

    [Fact]
    public async Task The_day_has_a_limit_of_letters_for_a_person_and_for_the_organization()
    {
        World.ExternalLimits.ExternalInvitations = 1;
        await SendAsync();
        Assert.Equal(ExternalInvitations.LimitCode, (await Member(World.AuthorA).SendAsync(Create([], submit: true) with { Stages = [Invited()] })).Error?.Code);

        World.ExternalLimits.ExternalInvitations = 50;
        World.ExternalSigning.InvitationsPerOrganizationPerDay = 1;
        Assert.Equal(ExternalInvitations.LimitCode, (await Member(World.RegistrarA).SendAsync(Create([], submit: true, unit: World.World.A.Id) with { Stages = [Invited()] })).Error?.Code);
    }

    [Fact]
    public async Task A_document_with_an_invited_person_takes_no_annexes_and_they_only_sign()
    {
        var draft = (await Member(World.AuthorA).SendAsync(Create([], submit: false) with { Stages = [Invited()] })).Ok();
        Assert.False((await Member(World.AuthorA).SendAsync(new AddAnnexCommand(draft, Upload("annex.pdf", "%PDF-1.4 annex")))).IsSuccess);

        var approver = new RouteStage([new RouteParticipant(Guid.Empty, ParticipantRole.Approve, Invitee: Partner)]);
        Assert.False((await Member(World.AuthorA).SendAsync(Create([], submit: false) with { Stages = [approver] })).IsSuccess);
    }

    [Fact]
    public async Task Only_the_author_reads_the_address_and_the_number_on_the_card()
    {
        var id = await SendAsync();

        var own = Assert.Single((await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok().Participants());
        Assert.Equal((Email, TaxNumber), (own.External?.Email, own.External?.TaxNumber));
        Assert.True(own.External?.Invitation?.CanRevoke);

        var other = Assert.Single((await Member(World.RegistrarA).SendAsync(new GetDocumentQuery(id))).Ok().Participants());
        Assert.Equal(Partner.Name, other.FullName);
        Assert.Equal((null, null), (other.External?.Email, other.External?.TaxNumber));
        Assert.False(other.External?.Invitation?.CanRevoke);
    }

    [Fact]
    public async Task The_signature_of_an_invited_person_that_ends_the_route_registers_the_document()
    {
        // Review R9-E02: the signature was saved past the registration, and the document stayed without a number.
        var saved = await Member(World.RegistrarA).SendAsync(new UpdateDocumentTypeCommand(
            BuiltInDocumentTypes.Order,
            "Вид",
            new DocumentTypeSettings(null, 10, true, null, false, null, [], DocumentNumbering.OnRegistration, BuiltInRegistrationJournals.Internal)));
        Assert.True(saved.IsSuccess, saved.Error?.Message);

        var id = await SendAsync();
        await EnterAsync(LetterCode());
        await ProveAsync();
        await SignAsInvitedAsync();

        var card = (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok();
        Assert.Equal((DocumentStatus.Signed, "ВН-2026/000001"), (card.Status, card.RegistrationNumber));
    }

    [Fact]
    public async Task The_upkeep_ends_what_ran_out()
    {
        await SendAsync();
        Pass(TimeSpan.FromDays(World.ExternalSigning.InvitationDays) + TimeSpan.FromMinutes(1));

        await Stranger().Get<ExternalUpkeep>().RunAsync(Token);

        Assert.Equal(ExternalInvitationState.Expired, (await InvitationAsync()).State);
        Assert.Contains(AuditActions.ExternalInvitationExpired, World.Audit.Actions());
    }

    /// <summary>
    /// A stage of the invited person alone.
    /// </summary>
    /// <returns>The stage.</returns>
    private static RouteStage Invited() => new([new RouteParticipant(Guid.Empty, ParticipantRole.Sign, Invitee: Partner)]);

    /// <summary>
    /// The signature of a statement with the person's key.
    /// </summary>
    /// <returns>The signature in base64.</returns>
    private static string Signature() => Convert.ToBase64String(DocumentWorld.ScriptedSignatureVerifier.File(Key));

    /// <summary>
    /// The services of a request nobody is signed in for.
    /// </summary>
    /// <returns>The services.</returns>
    private DocumentWorld.Session Stranger()
    {
        Dated.ChangeTracker.Clear();
        return World.As(null, Dated, new HashSet<string>(StringComparer.Ordinal), OrganizationAccess.Anonymous);
    }

    /// <summary>
    /// Sends a document only the invited person signs, and delivers the reaction that invites them.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> SendAsync()
    {
        var id = (await Member(World.AuthorA).SendAsync(Create([], submit: true) with { Stages = [Invited()] })).Ok();
        await SettleAsync(id);
        return id;
    }

    /// <summary>
    /// What the reaction to a change of a document does.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private Task SettleAsync(Guid id) => Stranger().Get<ExternalInvitations>().SettleAsync(id, Token);

    /// <summary>
    /// The code of the last letter.
    /// </summary>
    /// <returns>The code.</returns>
    private string LetterCode()
    {
        var text = World.World.Emails.Sent.Last(static m => m.To == Email).Text;
        return text[(text.IndexOf("/sign#", StringComparison.Ordinal) + "/sign#".Length)..].Split('\n')[0].Trim();
    }

    /// <summary>
    /// The newest invitation, as the database holds it.
    /// </summary>
    /// <returns>The invitation.</returns>
    private Task<ExternalInvitation> InvitationAsync()
        => World.Db.Set<ExternalInvitation>().AsNoTracking().OrderByDescending(static i => i.CreatedAt).FirstAsync(Token);

    /// <summary>
    /// What a code opens now.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The invitation, or <see langword="null"/>.</returns>
    private Task<Guid?> FindAsync(string code) => Stranger().Get<ExternalDesk>().FindByCodeAsync(InvitationCode.Read(code)!.Hash, Token);

    /// <summary>
    /// Begins the visit of a code in the browser of the tests.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>A task.</returns>
    private async Task EnterAsync(string code)
    {
        var invitation = await FindAsync(code);
        Assert.NotNull(invitation);
        Remember(Stranger().Get<ExternalSessions>().Begin(World.World.A.Id, invitation.Value, InvitationCode.Read(code)!.Hash));
    }

    /// <summary>
    /// Puts a visit into the cookie and reads it back, as the next request of the browser does.
    /// </summary>
    /// <param name="session">The visit.</param>
    private void Remember(ExternalSession session)
    {
        var sessions = Stranger().Get<ExternalSessions>();
        var answer = new DefaultHttpContext();
        sessions.Write(answer, session);
        var next = new DefaultHttpContext();
        next.Request.Headers.Cookie = answer.Response.Headers.SetCookie.ToString().Split(';')[0];
        Assert.Equal(session, sessions.Read(next));
        World.Requests.HttpContext = next;
    }

    /// <summary>
    /// Signs a new statement and sends it.
    /// </summary>
    /// <returns>The answer.</returns>
    private async Task<Result<ExternalSession>> TryProveAsync()
    {
        var statement = (await Stranger().SendAsync(new IssueExternalChallengeCommand())).Ok();
        return await Stranger().SendAsync(new IdentifyExternalSignerCommand(statement.Challenge, Signature()));
    }

    /// <summary>
    /// Proves who the person is.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task ProveAsync() => Remember((await TryProveAsync()).Ok());

    /// <summary>
    /// Signs the document as the invited person.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task SignAsInvitedAsync()
    {
        var turn = (await Stranger().SendAsync(new BeginExternalTurnCommand())).Ok();
        var bytes = DocumentWorld.ScriptedSignatureVerifier.File(Key);
        (await Stranger().SendAsync(new AddExternalSignatureCommand(
            turn.Profile.Format,
            turn.Profile.Packaging,
            turn.Profile.Level,
            KeyMediaType.File,
            new FileUpload(new MemoryStream(bytes), "signature.p7s", "application/pkcs7-signature", bytes.Length),
            turn.BaseSignatureId))).Ok();
    }
}
