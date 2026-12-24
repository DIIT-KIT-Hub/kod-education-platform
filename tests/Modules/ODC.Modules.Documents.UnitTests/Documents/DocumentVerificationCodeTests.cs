using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Commands.RevokeVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Domain;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Persistence;
using ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationQrCode;
using ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The public code of a document: who creates, reads and revokes it, and what it opens to anybody.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentVerificationCodeTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_signed_document_gets_one_code_for_everybody_who_sees_it()
    {
        var id = await SignedAsync();
        var none = (await Member(World.AuthorA).SendAsync(new GetVerificationCodeQuery(id))).Ok();
        Assert.Equal(new DocumentVerificationCodeDto(null, null, null, false, true, false), none);

        var created = (await Member(World.SignerA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        var again = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();

        Assert.Equal($"https://odc.test/verify/{World.World.A.Code}-{created.Code}", created.Address);
        Assert.Equal((created.Code, created.CreatedAt), (again.Code, again.CreatedAt));
        Assert.Equal((false, true), (created.CanRevoke, again.CanRevoke));
        Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.DocumentVerificationCodeCreated);

        // Neither the code nor its address stands in the database or in the audit trail.
        var stored = await Dated.DocumentVerificationCodes.AsNoTracking().SingleAsync(Token);
        var text = created.Code!.Replace("-", string.Empty, StringComparison.Ordinal);
        Assert.Equal(VerificationCodes.HashOf(text), stored.CodeHash);
        Assert.DoesNotContain(text, stored.EncryptedCode, StringComparison.Ordinal);
        Assert.DoesNotContain(World.Audit.Entries, e => e.Details?.Contains(created.Code, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task A_document_nobody_signed_gets_no_code()
    {
        var id = await RegisterAsync();

        Assert.False((await Member(World.AuthorA).SendAsync(new GetVerificationCodeQuery(id))).Ok().CanCreate);
        var refused = await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id));

        Assert.Equal((ErrorType.Conflict, "verification_unsigned"), (refused.Failure(), refused.Error?.Code));
    }

    [Fact]
    public async Task A_guest_reads_the_code_and_neither_creates_nor_revokes_one()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerB);
        (await SignAsync(World.SignerA, id)).Ok();

        Assert.False((await Guest(World.SignerB).SendAsync(new GetVerificationCodeQuery(id))).Ok().CanCreate);
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new CreateVerificationCodeCommand(id))).Failure());

        var created = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        var read = (await Guest(World.SignerB).SendAsync(new GetVerificationCodeQuery(id))).Ok();
        Assert.Equal((created.Address, false), (read.Address, read.CanRevoke));
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new RevokeVerificationCodeCommand(id))).Failure());
    }

    [Fact]
    public async Task Whoever_does_not_see_the_document_finds_no_code()
    {
        var id = await SignedAsync();
        (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();

        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetVerificationCodeQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new CreateVerificationCodeCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new RevokeVerificationCodeCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetVerificationQrCodeQuery(id))).Failure());
    }

    [Fact]
    public async Task The_author_and_a_manager_revoke_the_code_and_a_new_one_is_another()
    {
        var id = await SignedAsync();
        var first = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerA).SendAsync(new RevokeVerificationCodeCommand(id))).Failure());

        Assert.True((await Member(World.AuthorA).SendAsync(new RevokeVerificationCodeCommand(id))).IsSuccess);

        Assert.Null(await FindAsync(first));
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new RevokeVerificationCodeCommand(id))).Failure());
        var second = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        Assert.NotEqual(first.Code, second.Code);
        Assert.Null(await FindAsync(first));
        Assert.NotNull(await FindAsync(second));

        Assert.True((await Member(World.RegistrarA).SendAsync(new RevokeVerificationCodeCommand(id))).IsSuccess);
        Assert.Equal(2, World.Audit.Entries.Count(static e => e.Action == AuditActions.DocumentVerificationCodeRevoked));
        Assert.All(await Dated.DocumentVerificationCodes.AsNoTracking().ToListAsync(Token), static c => Assert.NotNull(c.RevokedById));
    }

    [Fact]
    public async Task The_database_keeps_one_code_in_force_per_document()
    {
        var id = await SignedAsync();
        (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();

        Dated.ChangeTracker.Clear();
        Dated.DocumentVerificationCodes.Add(new DocumentVerificationCode(id, VerificationCodes.HashOf(VerificationCodes.Create()), "encrypted", World.AuthorA.Id, World.Clock.Now));

        await Assert.ThrowsAsync<DbUpdateException>(() => Dated.SaveChangesAsync(Token));
    }

    [Fact]
    public async Task A_code_whose_keys_are_gone_is_said_to_be_unreadable_and_can_be_replaced()
    {
        var id = await SignedAsync();
        (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        await Dated.DocumentVerificationCodes.ExecuteUpdateAsync(static s => s.SetProperty(static c => c.EncryptedCode, "of-other-keys"), Token);

        var read = (await Member(World.AuthorA).SendAsync(new GetVerificationCodeQuery(id))).Ok();
        Assert.Equal(((string?)null, (string?)null, true, false, true), (read.Code, read.Address, read.IsUnreadable, read.CanCreate, read.CanRevoke));
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new GetVerificationQrCodeQuery(id))).Failure());

        Assert.True((await Member(World.AuthorA).SendAsync(new RevokeVerificationCodeCommand(id))).IsSuccess);
        Assert.False((await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok().IsUnreadable);
    }

    [Fact]
    public async Task The_qr_code_is_a_png_and_only_of_a_code_in_force()
    {
        var id = await SignedAsync();
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new GetVerificationQrCodeQuery(id))).Failure());
        (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();

        var image = (await Member(World.SignerA).SendAsync(new GetVerificationQrCodeQuery(id))).Ok();

        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Assert.Equal(png, image[..png.Length]);
    }

    [Fact]
    public async Task The_public_facts_are_few_and_name_nobody_who_has_not_signed()
    {
        var id = await RegisterAsync();
        (await SignAsync(World.SignerA, id)).Ok();
        var code = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        var document = await GetAsync(World.AuthorA, id);

        var facts = await FindAsync(code);

        Assert.NotNull(facts);
        Assert.Equal((World.World.A.Name, document.RegistrationNumber, DocumentKind.Order, VerifiedDocumentState.InSigning), (facts.OrganizationName, facts.RegistrationNumber, facts.Kind, facts.State));
        Assert.Equal((document.File.Sha256, document.File.Size), (facts.FileSha256, facts.FileSize));
        var signature = Assert.Single(facts.Signatures);
        Assert.Equal((World.SignerA.FullName, ParticipantRole.Sign, true), (signature.SignerName, signature.Role, signature.VerifiedByServer));
        Assert.Equal(World.SignerA.Email, signature.CertificateSerialNumber);

        // The serial number of the scripted certificate is the signer's address, so it is left out of the search below.
        var text = JsonSerializer.Serialize(facts with { Signatures = [signature with { CertificateSerialNumber = string.Empty }] }, JsonSerializerOptions.Web);
        string[] secrets = [document.Title, document.File.FileName, World.AuthorA.LastName, World.SignerA2.LastName, World.SignerA.Email!, "1234567899", id.ToString()];
        Assert.All(secrets, secret => Assert.DoesNotContain(JsonSerializer.Serialize(secret, JsonSerializerOptions.Web).Trim('"'), text, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_public_state_follows_the_document_and_a_correction_stays_unseen_until_it_is_sent()
    {
        var id = await RegisterAsync();
        (await SignAsync(World.SignerA, id)).Ok();
        var code = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        await RefuseAsync(id, World.SignerA2);
        Assert.Equal(VerifiedDocumentState.NotInForce, (await FindAsync(code))?.State);

        // The draft has another kind and lost the first signer.
        await CorrectAsync(id, "Інша назва", submit: false, World.SignerA2);
        var corrected = await FindAsync(code);
        Assert.Equal((VerifiedDocumentState.NotInForce, DocumentKind.Order, 0, 1), (corrected?.State, corrected?.Kind, corrected?.Signatures.Count, corrected?.AnnulledSignatures));

        await CorrectAsync(id, "Інша назва", submit: true, World.SignerA2);
        var sent = await FindAsync(code);
        Assert.Equal((VerifiedDocumentState.SentAgain, DocumentKind.Memo), (sent?.State, sent?.Kind));
    }

    [Fact]
    public async Task A_completed_document_stays_in_force_in_the_archive()
    {
        var id = await SignedAsync();
        var code = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        Assert.Equal(VerifiedDocumentState.Signed, (await FindAsync(code))?.State);

        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Archived))).IsSuccess);

        Assert.Equal(VerifiedDocumentState.Archived, (await FindAsync(code))?.State);
    }

    /// <summary>
    /// Registers a document its only signer has signed.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> SignedAsync()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        (await SignAsync(World.SignerA, id)).Ok();
        return id;
    }

    /// <summary>
    /// Looks a code up as the public page does.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The public facts, or <see langword="null"/>.</returns>
    private Task<VerifiedDocumentDto?> FindAsync(DocumentVerificationCodeDto code)
    {
        var address = VerificationAddress.Read(code.Address![(code.Address!.LastIndexOf('/') + 1)..]);
        return Member(World.AuthorA).Get<PublicVerification>().FindAsync(VerificationCodes.HashOf(address!.Code), Token);
    }
}
