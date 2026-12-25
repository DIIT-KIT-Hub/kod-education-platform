using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Commands.CloseAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.IssueAcquaintanceStatement;
using ODC.Modules.Documents.Acquaintance.Commands.SignAcquaintance;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Queries.DownloadAcquaintanceSignature;
using ODC.Modules.Documents.Acquaintance.Queries.GetDocumentAcquaintance;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Acquaintance;

/// <summary>
/// What a round opens to its people and for how long, and how they acknowledge the document: by a click or by a signature of
/// the cabinet's statement. The signatures are scripted ones: a real certificate is verified by the tests of the verifier.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AcquaintanceConfirmationTests(PostgresDatabase database) : AcquaintanceTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_round_opens_exactly_its_document_to_the_people_it_asks()
    {
        var document = await CompleteAsync();
        var other = await CompleteAsync();
        Assert.False(await SeesAsync(World.ReaderA, document));

        await AskAsync(document, [Named(World.ReaderA)]);

        Assert.True(await SeesAsync(World.ReaderA, document));
        Assert.False(await SeesAsync(World.ReaderA, other));
        Assert.False(await SeesAsync(World.SignerS, document));
    }

    [Fact]
    public async Task A_guest_sees_nothing_by_a_round()
    {
        var document = await CompleteAsync();
        await AskAsync(document, [Named(World.ReaderA)]);

        var answer = await Guest(World.ReaderA).SendAsync(new GetDocumentAcquaintanceQuery(document));

        Assert.Equal(ErrorType.NotFound, answer.Failure().Type);
    }

    [Fact]
    public async Task A_closed_round_keeps_the_document_open_only_to_those_who_acknowledged_it()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA), Named(World.SignerS)])).Ok();
        Assert.True((await ConfirmAsync(World.ReaderA, document, round)).IsSuccess);

        Assert.True((await Member(World.AuthorA).SendAsync(new CloseAcquaintanceCommand(document, round))).IsSuccess);

        Assert.True(await SeesAsync(World.ReaderA, document));
        Assert.False(await SeesAsync(World.SignerS, document));
        Assert.Equal(ErrorType.NotFound, (await ConfirmAsync(World.SignerS, document, round)).Error!.Type);
        Assert.Equal(AcquaintanceDesk.ClosedCode, (await Member(World.AuthorA).SendAsync(new CloseAcquaintanceCommand(document, round))).Error!.Code);
    }

    [Fact]
    public async Task Another_file_is_not_acknowledged()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA)])).Ok();

        var answer = await ConfirmAsync(World.ReaderA, document, round, new string('0', 64));

        Assert.Equal((ErrorType.Conflict, "document_changed"), (answer.Error!.Type, answer.Error.Code));
        Assert.Equal(AcquaintanceEntryState.Pending, Assert.Single(await EntriesAsync(round)).State);
    }

    [Fact]
    public async Task A_second_acknowledgement_changes_nothing_and_the_last_one_completes_the_round()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA), Named(World.SignerS)])).Ok();
        Assert.True((await ConfirmAsync(World.ReaderA, document, round)).IsSuccess);
        var first = (await EntriesAsync(round)).Single(e => e.MemberId == World.ReaderA.Id);
        Assert.Null(await CompletedAtAsync(round));

        Pass(TimeSpan.FromMinutes(5));
        Assert.True((await ConfirmAsync(World.ReaderA, document, round)).IsSuccess);
        Assert.Equal(first.AcknowledgedAt, (await EntriesAsync(round)).Single(e => e.MemberId == World.ReaderA.Id).AcknowledgedAt);
        Assert.Equal(Sha256, first.FileSha256);
        Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.DocumentAcquainted);

        Assert.True((await ConfirmAsync(World.SignerS, document, round)).IsSuccess);
        Assert.Equal(World.Clock.Now, await CompletedAtAsync(round));
    }

    [Fact]
    public async Task Whoever_is_not_in_the_round_acknowledges_nothing()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA)])).Ok();

        // The registrar sees the document, the signer of the subsidiary does not: both get the same answer.
        Assert.Equal(ErrorType.NotFound, (await ConfirmAsync(World.RegistrarA, document, round)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await ConfirmAsync(World.SignerS, document, round)).Error!.Type);
    }

    [Fact]
    public async Task The_document_waits_for_the_person_in_the_register_until_they_acknowledge_it()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA)], new DateOnly(2026, 10, 30))).Ok();

        var waiting = Assert.Single((await AwaitedAsync()).Items);
        Assert.Equal((document, round, Sha256), (waiting.Id, waiting.Acquaintance!.RoundId, waiting.Acquaintance.FileSha256));
        Assert.False(waiting.CanAct);

        await ConfirmAsync(World.ReaderA, document, round);
        Assert.Empty((await AwaitedAsync()).Items);

        async Task<PagedResult<DocumentListItemDto>> AwaitedAsync()
            => (await Member(World.ReaderA).SendAsync(new ListDocumentsQuery { Scope = DocumentScope.AwaitingMe, SortBy = "due" })).Ok();
    }

    [Fact]
    public async Task A_signed_acknowledgement_keeps_the_statement_and_adds_no_signature_to_the_document()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA)], requiresSignature: true)).Ok();
        Assert.Equal(AcquaintanceRecorder.SignatureRequiredCode, (await ConfirmAsync(World.ReaderA, document, round)).Error!.Code);

        var issued = (await Member(World.ReaderA).SendAsync(new IssueAcquaintanceStatementCommand(document, round, Sha256))).Ok();
        var text = Encoding.UTF8.GetString(Convert.FromBase64String(issued.Data));
        Assert.Contains(Sha256, text, StringComparison.Ordinal);
        Assert.Contains(round.ToString(), text, StringComparison.Ordinal);
        Assert.Contains(World.ReaderA.Id.ToString(), text, StringComparison.Ordinal);
        Assert.Contains("https://odc.test", text, StringComparison.Ordinal);

        Assert.True((await SignAsync(World.ReaderA, document, round, issued.Token)).IsSuccess);

        Assert.True(World.Verifier.Last!.Enveloped);
        Assert.Equal(text, Encoding.UTF8.GetString(World.Verifier.Last.Document.Span));
        var entry = Assert.Single(await EntriesAsync(round));
        Assert.Equal((AcquaintanceEntryState.Acknowledged, "serial-1"), (entry.State, entry.Signature!.CertificateSerialNumber));
        Assert.Equal(text, Encoding.UTF8.GetString(entry.Signature.Statement));
        Assert.Empty((await GetAsync(World.AuthorA, document)).Signatures);

        var file = (await Member(World.AuthorA).SendAsync(new DownloadAcquaintanceSignatureQuery(document, round, entry.Id))).Ok();
        Assert.EndsWith(".p7s", file.FileName, StringComparison.Ordinal);
        Assert.Contains(AuditActions.AcquaintanceExported, World.Audit.Actions());
    }

    [Fact]
    public async Task A_statement_serves_only_its_person_its_round_and_ten_minutes()
    {
        var document = await CompleteAsync();
        var first = (await AskAsync(document, [Named(World.ReaderA), Named(World.UnitViewerHr)], requiresSignature: true)).Ok();
        var second = (await AskAsync(document, [Named(World.ReaderA)], requiresSignature: true)).Ok();
        var issued = (await Member(World.ReaderA).SendAsync(new IssueAcquaintanceStatementCommand(document, first, Sha256))).Ok();

        Assert.Equal(AcquaintanceStatements.InvalidCode, (await SignAsync(World.UnitViewerHr, document, first, issued.Token)).Error!.Code);
        Assert.Equal(AcquaintanceStatements.InvalidCode, (await SignAsync(World.ReaderA, document, second, issued.Token)).Error!.Code);
        Assert.Equal(AcquaintanceStatements.InvalidCode, (await SignAsync(World.ReaderA, document, first, "changed")).Error!.Code);
        Pass(AcquaintanceStatements.Lifetime);
        Assert.Equal(AcquaintanceStatements.InvalidCode, (await SignAsync(World.ReaderA, document, first, issued.Token)).Error!.Code);
        Assert.All(await EntriesAsync(first), static e => Assert.Equal(AcquaintanceEntryState.Pending, e.State));
    }

    [Fact]
    public async Task An_unconfirmed_taxpayer_number_signs_no_statement()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Named(World.ReaderA)], requiresSignature: true)).Ok();
        World.SetTaxNumber(World.ReaderA, TestTaxNumbers.Next(), confirmed: false);

        var issued = await Member(World.ReaderA).SendAsync(new IssueAcquaintanceStatementCommand(document, round, Sha256));

        Assert.Equal("tax_number_unconfirmed", issued.Failure().Code);
    }

    [Fact]
    public async Task The_permission_counts_only_over_the_units_where_a_position_grants_it()
    {
        var document = await CompleteAsync();
        var keeper = new HashSet<string> { Permissions.Documents.View, Permissions.Documents.Acquaint };

        // The permission alone, with no position that grants it, keeps no rounds.
        await AskAsync(document, [Named(World.ReaderA)]);
        var answer = (await World.As(World.ReaderA, Dated, keeper).SendAsync(new GetDocumentAcquaintanceQuery(document))).Ok();
        Assert.False(answer.CanKeep);
        Assert.Empty(answer.Rounds);
        Assert.Single(answer.Mine);

        // Held in the unit of the document and in another one.
        var role = new Role("keeper", "keeper", null, isSystem: false);
        role.SetPermissions([Permissions.Documents.View, Permissions.Documents.ViewOrganization, Permissions.Documents.Acquaint]);
        World.World.Master.Roles.Add(role);
        var here = World.Person("keeper.hr@example.com", "Руденко", "Роман", World.World.AHr, role);
        var elsewhere = World.Person("keeper.lab@example.com", "Савченко", "Соломія", Laboratory, role);
        Assert.True((await Member(here).SendAsync(new GetDocumentAcquaintanceQuery(document))).Ok().CanKeep);
        Assert.False((await Member(elsewhere).SendAsync(new GetDocumentAcquaintanceQuery(document))).Ok().CanKeep);
    }

    /// <summary>
    /// Sends a scripted signature of a statement.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="token">The token of the statement.</param>
    /// <returns>The answer.</returns>
    private Task<Result> SignAsync(User user, Guid documentId, Guid roundId, string token)
        => Member(user).SendAsync(new SignAcquaintanceCommand(documentId, roundId, token, Convert.ToBase64String(DocumentWorld.ScriptedSignatureVerifier.File("serial-1"))));

    /// <summary>
    /// When a round was completed.
    /// </summary>
    /// <param name="roundId">The round.</param>
    /// <returns>The moment, if it was.</returns>
    private async Task<DateTimeOffset?> CompletedAtAsync(Guid roundId)
    {
        await using var db = World.OpenContext();
        return await db.AcquaintanceRounds.Where(r => r.Id == roundId).Select(static r => r.CompletedAt).SingleAsync(Token);
    }
}
