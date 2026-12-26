using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Resolutions.Commands.IssueResolutionStatement;
using ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;
using ODC.Modules.Documents.Resolutions.Commands.SignResolution;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Queries.DownloadResolutionSignature;
using ODC.Modules.Documents.Resolutions.Queries.GetResolutionSignature;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.Substitution.Commands.RecordAbsence;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Resolutions;

/// <summary>
/// Resolutions signed with the key of their author: the statement, what is refused, a change after the signature and the
/// types of documents that ask for one. The signatures are scripted ones: a real certificate is verified by the tests of the
/// verifier.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ResolutionSigningTests(PostgresDatabase database) : ResolutionTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The digest of the file every document of these tests has.
    /// </summary>
    private static readonly string Sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("%PDF-1.4 document")));

    [Fact]
    public async Task The_statement_repeats_the_resolution_and_is_kept_with_the_signature()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today.AddDays(5), Leads(World.ReaderA), Helps(World.SignerA2))).Ok();

        var issued = (await IssueAsync(Head, id)).Ok();
        var text = Encoding.UTF8.GetString(Convert.FromBase64String(issued.Data));
        Assert.Equal(World.Clock.Now + ResolutionStatements.Lifetime, issued.ExpiresAt);
        foreach (var part in new[] { document.ToString(), id.ToString(), Sha256, "> Підготувати відповідь", World.ReaderA.Id.ToString(), World.SignerA2.Id.ToString(), Head.Id.ToString(), "2026-10-26", "https://odc.test" })
        {
            Assert.Contains(part, text, StringComparison.Ordinal);
        }

        Assert.True((await SignAsync(Head, id, issued.Token)).IsSuccess);

        Assert.Equal((true, true), (World.Verifier.Last!.Enveloped, World.Verifier.Last.AtReceipt));
        Assert.Equal(text, Encoding.UTF8.GetString(World.Verifier.Last.Document.Span));
        Assert.Contains(AuditActions.ResolutionSigned, World.Audit.Actions());
        var shown = Assert.Single((await SectionAsync(World.ReaderA, document)).Items);
        var signature = Assert.Single(shown.Signatures);
        Assert.True(signature.IsCurrent);

        var details = (await Member(World.ReaderA).SendAsync(new GetResolutionSignatureQuery(id, signature.Id))).Ok();
        Assert.Equal((text, "serial-1", true), (details.Statement, details.CertificateSerialNumber, details.IsCurrent));
        var file = (await Member(Head).SendAsync(new DownloadResolutionSignatureQuery(id, signature.Id))).Ok();
        Assert.EndsWith(".p7s", file.FileName, StringComparison.Ordinal);
        Assert.Contains(AuditActions.ResolutionSignatureDownloaded, World.Audit.Actions());

        // Whoever does not see the resolution finds neither it nor its signature.
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new GetResolutionSignatureQuery(id, signature.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(Head).SendAsync(new DownloadResolutionSignatureQuery(id, Guid.NewGuid()))).Failure());
    }

    [Fact]
    public async Task A_statement_serves_its_author_its_resolution_and_ten_minutes_once()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, null, Leads(World.ReaderA))).Ok();
        var other = (await WriteAsync(Head, document, null, Leads(World.ReaderA))).Ok();
        var issued = (await IssueAsync(Head, id)).Ok();

        Assert.Equal(ResolutionStatements.InvalidCode, (await SignAsync(World.ReaderA, id, issued.Token)).Error?.Code);
        Assert.Equal(ResolutionStatements.InvalidCode, (await SignAsync(Head, other, issued.Token)).Error?.Code);
        Assert.Equal(ResolutionStatements.InvalidCode, (await SignAsync(Head, id, "changed")).Error?.Code);

        Pass(ResolutionStatements.Lifetime);
        Assert.Equal(ResolutionStatements.InvalidCode, (await SignAsync(Head, id, issued.Token)).Error?.Code);

        var fresh = (await IssueAsync(Head, id)).Ok();
        Assert.True((await SignAsync(Head, id, fresh.Token)).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await SignAsync(Head, id, fresh.Token)).Error?.Type);
        Assert.Equal(1, await SignaturesAsync());
    }

    [Fact]
    public async Task A_refused_signature_keeps_nothing()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, null, Leads(World.ReaderA))).Ok();
        var issued = (await IssueAsync(Head, id)).Ok();

        // The verifier's own refusal: another person's certificate, or a signature of other bytes.
        World.Verifier.Refusal = Error.Validation("Сертифікат видано іншій людині.", "certificate_other_person");
        Assert.Equal("certificate_other_person", (await SignAsync(Head, id, issued.Token)).Error?.Code);
        World.Verifier.Refusal = null;
        Assert.Equal("signature_unreadable", (await Member(Head).SendAsync(new SignResolutionCommand(id, issued.Token, "не base64"))).Error?.Code);

        World.SetTaxNumber(Head, TestTaxNumbers.Next(), confirmed: false);
        Assert.Equal("tax_number_unconfirmed", (await IssueAsync(Head, id)).Error?.Code);
        Assert.Equal("tax_number_unconfirmed", (await SignAsync(Head, id, issued.Token)).Error?.Code);
        Assert.Equal(0, await SignaturesAsync());
    }

    [Fact]
    public async Task Only_the_author_signs()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, null, Leads(World.ReaderA))).Ok();

        Assert.Equal(ErrorType.Forbidden, (await IssueAsync(World.ReaderA, id)).Failure());
        Assert.Equal(ErrorType.Forbidden, (await IssueAsync(World.RegistrarA, id)).Failure());
        Assert.Equal(ErrorType.NotFound, (await IssueAsync(World.SignerA, id)).Failure());
        Assert.Equal("concurrency", (await Member(Head).SendAsync(new IssueResolutionStatementCommand(id, 99))).Error?.Code);
    }

    [Fact]
    public async Task A_change_after_the_signature_is_marked_until_the_author_signs_again()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today, Leads(World.ReaderA))).Ok();
        Assert.True((await SignAsync(Head, id, (await IssueAsync(Head, id)).Ok().Token)).IsSuccess);

        Assert.True((await Member(Head).SendAsync(new MoveResolutionDueCommand(id, Today.AddDays(2), "Чекаємо на лист", await ResolutionRevisionAsync(id)))).IsSuccess);
        var changed = Assert.Single((await SectionAsync(Head, document)).Items);
        Assert.False(Assert.Single(changed.Signatures).IsCurrent);
        Assert.Equal((ResolutionState.Active, true), (changed.State, changed.CanSign));

        Assert.True((await SignAsync(Head, id, (await IssueAsync(Head, id)).Ok().Token)).IsSuccess);
        var again = Assert.Single((await SectionAsync(Head, document)).Items);
        Assert.Equal(2, again.Signatures.Count);
        Assert.Single(again.Signatures, static s => s.IsCurrent);
        Assert.False(again.CanSign);
    }

    [Fact]
    public async Task What_changed_while_the_signature_was_checked_was_not_signed()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, Today, Leads(World.ReaderA))).Ok();
        var issued = (await IssueAsync(Head, id)).Ok();
        World.Verifier.Meanwhile = async () =>
        {
            await using var db = World.OpenContext();
            var resolution = await db.Resolutions.Include(static r => r.Assignees).SingleAsync(r => r.Id == id, Token);
            db.ResolutionDueChanges.Add(resolution.MoveDue(Today.AddDays(1), "Причина", Head.Id, World.Clock.Now, null, null));
            await db.SaveChangesAsync(Token);
        };

        Assert.Equal("concurrency", (await SignAsync(Head, id, issued.Token)).Error?.Code);
        Assert.Equal(0, await SignaturesAsync());
    }

    [Fact]
    public async Task A_type_that_asks_for_a_signature_keeps_a_draft_from_its_people()
    {
        await RequireAsync();
        var document = await RegisterAsync(submit: true, World.SignerA);

        var id = (await WriteAsync(Head, document, Today.AddDays(5), Leads(World.ReaderA))).Ok();

        Assert.Contains(AuditActions.ResolutionDrafted, World.Audit.Actions());
        Assert.DoesNotContain(AuditActions.ResolutionCreated, World.Audit.Actions());
        Assert.Empty(Assigned());
        Assert.Equal(ErrorType.NotFound, (await ReportAsync(World.ReaderA, id)).Failure());
        var section = await SectionAsync(Head, document);
        Assert.True(section.RequiresSignature);
        var draft = Assert.Single(section.Items);
        Assert.Equal((ResolutionState.Draft, true, true), (draft.State, draft.RequiresSignature, draft.CanSign));

        Assert.True((await SignAsync(Head, id, (await IssueAsync(Head, id)).Ok().Token)).IsSuccess);

        Assert.Equal([World.ReaderA.Id], Assigned());
        Assert.Equal(ResolutionState.Active, Assert.Single((await SectionAsync(World.ReaderA, document)).Items).State);
        Assert.True((await ReportAsync(World.ReaderA, id)).IsSuccess);
    }

    [Fact]
    public async Task A_substitute_never_signs_for_the_author()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await WriteAsync(Head, document, null, Leads(World.ReaderA))).Ok();
        Assert.True((await Member(Head).SendAsync(new RecordAbsenceCommand(Head.Id, World.RegistrarA.Id, Today, Today.AddDays(3), null))).IsSuccess);

        Assert.Equal(ErrorType.Forbidden, (await IssueAsync(World.RegistrarA, id)).Failure());
    }

    private async Task<Result<ResolutionStatementDto>> IssueAsync(User user, Guid id)
        => await Member(user).SendAsync(new IssueResolutionStatementCommand(id, await ResolutionRevisionAsync(id)));

    private Task<Result> SignAsync(User user, Guid id, string token)
        => Member(user).SendAsync(new SignResolutionCommand(id, token, Convert.ToBase64String(DocumentWorld.ScriptedSignatureVerifier.File("serial-1"))));

    private async Task<int> SignaturesAsync()
    {
        await using var db = World.OpenContext();
        return await db.ResolutionSignatures.CountAsync(Token);
    }

    private async Task RequireAsync()
    {
        await using var db = World.OpenContext();
        (await db.DocumentTypes.SingleAsync(static t => t.Id == BuiltInDocumentTypes.Order, Token)).RequireSignedResolutions(true);
        await db.SaveChangesAsync(Token);
    }

    private List<Guid> Assigned()
        => [.. World.NotificationEvents.Received.Where(static r => r.Notification.Kind == NotificationKind.ResolutionAssigned).Select(static r => r.UserId)];
}
