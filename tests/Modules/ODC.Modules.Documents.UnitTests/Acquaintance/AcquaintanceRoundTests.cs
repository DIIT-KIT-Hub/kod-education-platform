using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Commands.AddNewEmployees;
using ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Queries.CountAcquaintanceRecipients;
using ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Acquaintance;

/// <summary>
/// Whom a round of acquaintance asks: units with and without the units inside them, positions, people, each once; who may
/// begin one, and over what.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AcquaintanceRoundTests(PostgresDatabase database) : AcquaintanceTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_unit_is_expanded_into_the_people_who_may_open_documents()
    {
        var document = await CompleteAsync();
        var counted = (await Member(World.AuthorA).SendAsync(new CountAcquaintanceRecipientsQuery(document, [Unit(Laboratory.Id)], false))).Ok();
        Assert.Equal((2, 0, 1, AcquaintanceRound.MaxRecipients), (counted.Count, counted.Acknowledged, counted.WithoutAccess, counted.Limit));

        var round = (await AskAsync(document, [Unit(Laboratory.Id)])).Ok();

        var asked = await EntriesAsync(round);
        Assert.Equal(new[] { LabReader.Id, LabClerk.Id }.Order(), asked.Select(static e => e.MemberId).Order());
        Assert.All(asked, static e => Assert.Equal("Лабораторія", e.UnitName));
        Assert.Contains(AuditActions.AcquaintanceStarted, World.Audit.Actions());
    }

    [Fact]
    public async Task Sub_units_count_only_when_asked_for_and_nobody_is_asked_twice()
    {
        var document = await CompleteAsync();
        var alone = (await AskAsync(document, [Unit(Laboratory.Id)])).Ok();
        Assert.Equal(new[] { LabReader.Id, LabClerk.Id }.Order(), (await EntriesAsync(alone)).Select(static e => e.MemberId).Order());

        // The unit, the unit inside it and one of its people by name.
        var whole = (await AskAsync(document, [Unit(Laboratory.Id, withSubUnits: true), Unit(Workshop.Id), Named(LabReader)])).Ok();
        Assert.Equal(new[] { LabReader.Id, LabClerk.Id, WorkshopReader.Id }.Order(), (await EntriesAsync(whole)).Select(static e => e.MemberId).Order());
    }

    [Fact]
    public async Task A_position_names_the_holders_of_the_role_in_the_unit()
    {
        var document = await CompleteAsync();
        var clerks = new RecipientChoice(AcquaintanceSourceKind.Position, Laboratory.Id, World.Clerk.Id, false);

        var round = (await AskAsync(document, [clerks])).Ok();

        Assert.Equal(LabClerk.Id, Assert.Single(await EntriesAsync(round)).MemberId);
    }

    [Fact]
    public async Task An_inactive_person_is_not_asked()
    {
        var document = await CompleteAsync();
        await World.Db.Members.Where(m => m.Id == World.ReaderA.Id).ExecuteUpdateAsync(static s => s.SetProperty(static m => m.IsActive, false), Token);

        Assert.Equal(ErrorType.Validation, (await AskAsync(document, [Named(World.ReaderA)])).Failure());
    }

    [Fact]
    public async Task Whoever_acknowledged_the_same_file_before_is_left_out()
    {
        var document = await CompleteAsync();
        var first = (await AskAsync(document, [Named(World.ReaderA)])).Ok();
        Assert.True((await ConfirmAsync(World.ReaderA, document, first)).IsSuccess);

        var counted = (await Member(World.AuthorA).SendAsync(new CountAcquaintanceRecipientsQuery(document, [Named(World.ReaderA), Named(World.UnitViewerHr)], false))).Ok();
        Assert.Equal((1, 1), (counted.Count, counted.Acknowledged));

        // An acknowledgement by a click does not stand for a signed one.
        var signed = (await Member(World.AuthorA).SendAsync(new CountAcquaintanceRecipientsQuery(document, [Named(World.ReaderA)], true))).Ok();
        Assert.Equal((1, 0), (signed.Count, signed.Acknowledged));
    }

    [Fact]
    public async Task Only_a_completed_document_is_brought_to_notice()
    {
        var document = await RegisterAsync();

        Assert.Equal("acquaintance_not_completed", (await AskAsync(document, [Named(World.ReaderA)])).Error?.Code);
    }

    [Fact]
    public async Task Only_whoever_keeps_the_rounds_of_the_document_begins_one()
    {
        var document = await CompleteAsync();
        var command = new StartAcquaintanceCommand(document, [Named(World.ReaderA)], null, null, false);

        // The approver of the route sees the document and creates documents of their own, but keeps no rounds of this one.
        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerA).SendAsync(command)).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerS).SendAsync(command)).Failure());
        Assert.True((await Member(World.RegistrarA).SendAsync(command)).IsSuccess);
    }

    [Fact]
    public async Task People_who_joined_the_unit_since_are_added_only_on_purpose()
    {
        var document = await CompleteAsync();
        var round = (await AskAsync(document, [Unit(Laboratory.Id)])).Ok();
        var newcomer = World.Person("new.a@example.com", "Мельник", "Марія", Laboratory, World.Reader);
        Assert.False(await SeesAsync(newcomer, document));
        var sheet = (await Member(World.AuthorA).SendAsync(new GetAcquaintanceSheetQuery(document, round))).Ok();
        Assert.Equal((2, 1), (sheet.Round.Recipients, sheet.NewEmployees));

        Assert.True((await Member(World.AuthorA).SendAsync(new AddNewEmployeesCommand(document, round))).IsSuccess);

        Assert.True(await SeesAsync(newcomer, document));
        sheet = (await Member(World.AuthorA).SendAsync(new GetAcquaintanceSheetQuery(document, round))).Ok();
        Assert.Equal((3, 0), (sheet.Round.Recipients, sheet.NewEmployees));
        Assert.Contains(AuditActions.AcquaintanceRecipientsAdded, World.Audit.Actions());
    }

    [Fact]
    public async Task An_acquainted_person_reads_neither_the_former_version_nor_the_refusals()
    {
        // Review R2-E03: the history of the same person begins with the round, the card did not.
        var id = await CreateAsync(submit: true);
        (await SignAsync(World.SignerA, id)).Ok();
        Assert.True((await World.As(World.SignerA2).SendAsync(new RejectDocumentCommand(id, "Помилкові суми премій"))).IsSuccess);
        var corrected = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, true, Upload("v2.pdf", "%PDF-1.4 v2")));
        Assert.True(corrected.IsSuccess, corrected.Error?.Message);
        (await SignAsync(World.SignerA, id)).Ok();
        var full = await GetAsync(World.AuthorA, id);
        var annulled = Assert.Single(full.AnnulledSignatures);
        Assert.Single(full.Refusals);
        Pass(TimeSpan.FromMinutes(1));
        (await AskAsync(id, [Named(LabReader)])).Ok();

        var card = await GetAsync(LabReader, id);

        Assert.Empty(card.AnnulledSignatures);
        Assert.Empty(card.Refusals);
        Assert.Empty((await Member(LabReader).SendAsync(new GetDocumentVerificationQuery(id))).Ok().AnnulledSignatures);
        Assert.Equal(ErrorType.NotFound, (await World.As(LabReader).SendAsync(new GetAnnulledSignatureFileQuery(id, annulled.Id, SignedVersion: true))).Failure());

        // The signer on the route reads them as before.
        Assert.Single((await GetAsync(World.SignerA, id)).AnnulledSignatures);
    }

    [Fact]
    public async Task Two_thousand_people_are_asked_in_one_command_without_a_statement_for_each()
    {
        var document = await CompleteAsync();
        for (var i = 0; i < AcquaintanceRound.MaxRecipients; i++)
        {
            World.Person($"many{i}@example.com", "Багато", $"Людина{i}", Workshop, World.Reader, save: false);
        }

        await World.Db.SaveChangesAsync(Token);
        await World.World.Master.SaveChangesAsync(Token);

        // The reader of the workshop is one person too many.
        var command = new StartAcquaintanceCommand(document, [Unit(Workshop.Id)], null, null, false);
        Assert.Equal(AcquaintanceRecipients.TooManyCode, (await Member(World.AuthorA).SendAsync(command)).Error?.Code);

        await World.Db.Members.Where(m => m.Id == WorkshopReader.Id).ExecuteUpdateAsync(static s => s.SetProperty(static m => m.IsActive, false), Token);
        var sql = new SqlRecorder();
        await using var db = World.OpenContext(sql);
        var round = (await World.As(World.AuthorA, db).SendAsync(command)).Ok();

        await using var check = World.OpenContext();
        Assert.Equal(AcquaintanceRound.MaxRecipients, await check.AcquaintanceEntries.CountAsync(e => e.RoundId == round, Token));
        Assert.InRange(sql.Commands.Count(static c => c.Contains("INSERT INTO acquaintance_entries", StringComparison.Ordinal)), 1, 10);

        // The people are read, saved and told in batches.
        Assert.InRange(sql.Commands.Count, 1, 200);
    }
}
