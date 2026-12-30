using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;
using ODC.Modules.Documents.Appeals.Commands.LinkAppealFile;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Options;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Queries.GetAppeal;
using ODC.Modules.Documents.Appeals.Queries.GetAppealReport;
using ODC.Modules.Documents.Appeals.Queries.SearchAppeals;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// Who sees an appeal and its applicant, and how the applicant's personal data goes.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AppealAccessTests(PostgresDatabase database) : AppealTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task An_appeal_of_another_unit_is_not_there_and_its_executor_sees_theirs_alone()
    {
        var given = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));
        var other = await TakeAsync(Manager, Received(World.World.A));

        Assert.Equal(ErrorType.NotFound, (await Member(ManagerHr).SendAsync(new GetAppealQuery(given))).Failure());
        Assert.Equal(ErrorType.NotFound, (await AssignAsync(ManagerHr, given, World.World.AHr, null)).Failure());
        Assert.Empty(await ListAsync(ManagerHr, new AppealSearchRequestDto(AppealListView.All)));

        var card = await CardAsync(World.ReaderA, given);
        Assert.Equal(Applicant, card.Applicant!.Name);
        Assert.True(card.Rights.CanAnswer);
        Assert.False(card.Rights.CanAssign || card.Rights.CanClose || card.Rights.CanErase);
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetAppealQuery(other))).Failure());
        Assert.Equal(given, Assert.Single(await ListAsync(World.ReaderA, new AppealSearchRequestDto(AppealListView.All))).Id);
        Assert.Equal(ErrorType.Forbidden, (await CloseAsync(World.ReaderA, given, Today)).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new GetAppealReportQuery(Today, Today))).Failure());
    }

    [Fact]
    public async Task The_applicant_is_hidden_from_a_viewer_outside_the_responsible_unit()
    {
        var id = await TakeAsync(ManagerHr, Received(World.World.AHr) with { ResponsibleUnitId = World.World.A.Id });

        var hidden = await CardAsync(ViewerHr, id);
        Assert.True(hidden.IsApplicantHidden);
        Assert.Null(hidden.Applicant);
        Assert.Null(hidden.Summary);
        Assert.All(hidden.Timeline, static a => Assert.Null(a.Note));
        Assert.Null(Assert.Single(await ListAsync(ViewerHr, new AppealSearchRequestDto(AppealListView.All))).ApplicantName);
        Assert.Equal(Applicant, (await CardAsync(ViewerA, id)).Applicant!.Name);
        Assert.Equal(Applicant, (await CardAsync(ManagerHr, id)).Applicant!.Name);

        // Only who manages the appeals finds one by the applicant's name.
        var byName = new AppealSearchRequestDto(AppealListView.All, Search: "Оксана");
        Assert.Single(await ListAsync(ManagerHr, byName));
        Assert.Empty(await ListAsync(ViewerA, byName));
        Assert.Empty(await ListAsync(ViewerHr, byName));
        Assert.Single(await ListAsync(ViewerHr, byName with { Search = "дороги" }));
    }

    [Fact]
    public async Task A_guest_sees_no_appeal()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));

        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerB).SendAsync(new GetAppealQuery(id))).Failure());
        Assert.Empty((await Guest(World.SignerB).SendAsync(new SearchAppealsQuery(new AppealSearchRequestDto(AppealListView.All)))).Ok().Items);
    }

    [Fact]
    public async Task A_substitute_sees_the_open_appeals_of_an_absent_executor()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new GetAppealQuery(id))).Failure());

        await StandInAsync(World.ReaderA, World.SignerA);

        Assert.True((await CardAsync(World.SignerA, id)).Rights.CanAnswer);
        Assert.Single(await ListAsync(World.SignerA, new AppealSearchRequestDto()));
        Assert.True((await CloseAsync(Manager, id, Today)).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new GetAppealQuery(id))).Failure());
    }

    [Fact]
    public async Task The_register_is_narrowed_to_an_executor_and_never_opened_by_it()
    {
        var mine = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));
        var absent = await TakeAsync(Manager, Received(World.World.A, World.SignerA));
        var other = await TakeAsync(Manager, Received(World.World.A));
        var filter = new AppealSearchRequestDto(AppealListView.All);

        // Of all a manager reads, one person's; of what the person themselves reads, nothing more by any filter.
        Assert.Equal([mine], (await ListAsync(Manager, filter with { ExecutorId = World.ReaderA.Id })).Select(static a => a.Id));
        Assert.Empty(await ListAsync(Manager, filter with { IsMine = true }));
        Assert.Equal([mine], (await ListAsync(World.ReaderA, filter with { IsMine = true })).Select(static a => a.Id));
        Assert.Empty(await ListAsync(World.ReaderA, filter with { ExecutorId = World.SignerA.Id }));

        await StandInAsync(World.SignerA, World.ReaderA);
        var both = (await ListAsync(World.ReaderA, filter)).Select(static a => a.Id).ToHashSet();
        Assert.True(both.SetEquals([mine, absent]));
        Assert.True(both.SetEquals((await ListAsync(World.ReaderA, filter with { IsMine = true })).Select(static a => a.Id)));
        Assert.DoesNotContain(other, both);
    }

    [Fact]
    public async Task The_menu_is_told_of_the_appeals_of_an_executor_and_of_their_substitute()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));

        Assert.True(await HasDutyAsync(Member(World.ReaderA)));
        Assert.False(await HasDutyAsync(Member(Manager)));
        Assert.False(await HasDutyAsync(Member(World.SignerA)));
        Assert.False(await HasDutyAsync(Guest(World.ReaderA)));

        await StandInAsync(World.ReaderA, World.SignerA);
        Assert.True(await HasDutyAsync(Member(World.SignerA)));

        Assert.True((await CloseAsync(Manager, id, Today)).IsSuccess);
        Assert.False(await HasDutyAsync(Member(World.ReaderA)));
        Assert.False(await HasDutyAsync(Member(World.SignerA)));
    }

    [Fact]
    public async Task A_received_document_opens_to_the_executor_until_the_applicant_is_erased()
    {
        var letter = await ReceiveAsync("15");
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetDocumentQuery(letter))).Failure());

        Assert.True((await Member(Manager).SendAsync(new LinkAppealFileCommand(id, letter, await AppealRevisionAsync(id)))).IsSuccess);
        Assert.True((await Member(World.ReaderA).SendAsync(new GetDocumentQuery(letter))).IsSuccess);
        Assert.True(Assert.Single((await CardAsync(World.ReaderA, id)).Files).CanOpen);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerS).SendAsync(new GetDocumentQuery(letter))).Failure());

        // A document of the organization's own is no received one.
        var own = await RegisterAsync(submit: true, World.SignerA);
        Assert.Equal(ErrorType.Validation, (await Member(Manager).SendAsync(new LinkAppealFileCommand(id, own, await AppealRevisionAsync(id)))).Failure());

        Assert.True((await CloseAsync(Manager, id, Today)).IsSuccess);
        Assert.True((await EraseAsync(id)).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetDocumentQuery(letter))).Failure());
    }

    [Fact]
    public async Task Erasing_takes_the_applicant_away_and_leaves_the_numbers()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        Assert.Equal(ErrorType.Validation, (await EraseAsync(id)).Failure());
        Assert.True((await CloseAsync(Manager, id, Today)).IsSuccess);
        var before = (await Member(Manager).SendAsync(new GetAppealReportQuery(Today, Today))).Ok().Total;

        Assert.True((await EraseAsync(id)).IsSuccess);

        await using var db = World.OpenContext();
        var appeal = await db.Appeals.Include(static a => a.Actions).SingleAsync(a => a.Id == id, Token);
        Assert.All(new[] { appeal.ApplicantName, appeal.ApplicantKey, appeal.ApplicantAddress, appeal.ApplicantPhone, appeal.ApplicantEmail, appeal.SocialCategory, appeal.Summary }, static v => Assert.Null(v));
        Assert.All(appeal.Actions, static a => Assert.Null(a.Note));
        Assert.Equal((AppealState.Closed, "Ремонт дороги"), (appeal.State, appeal.Subject));
        Assert.Equal(before, (await Member(Manager).SendAsync(new GetAppealReportQuery(Today, Today))).Ok().Total);
        Assert.Contains(AuditActions.AppealApplicantErased, World.Audit.Actions());
        Assert.False((await CardAsync(Manager, id)).Rights.CanReopen);
    }

    [Fact]
    public async Task What_names_the_applicant_never_shows_in_the_audit_trail()
    {
        string[] masked = [nameof(Appeal.ApplicantName), nameof(Appeal.ApplicantAddress), nameof(Appeal.ApplicantPhone), nameof(Appeal.ApplicantEmail), nameof(Appeal.SocialCategory), nameof(Appeal.Summary)];

        Assert.All(masked, static name => Assert.True(typeof(Appeal).GetProperty(name)!.IsDefined(typeof(AuditMaskAttribute), inherit: false), name));
        Assert.True(typeof(Appeal).GetProperty(nameof(Appeal.ApplicantKey))!.IsDefined(typeof(AuditIgnoreAttribute), inherit: false));
        Assert.True(typeof(AppealAction).GetProperty(nameof(AppealAction.Note))!.IsDefined(typeof(AuditMaskAttribute), inherit: false));

        var id = await TakeAsync(Manager, Received(World.World.A));
        Assert.True((await CloseAsync(Manager, id, Today)).IsSuccess);
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Details?.Contains(Applicant, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task The_retention_erases_only_what_was_closed_long_ago()
    {
        var closed = await TakeAsync(Manager, Received(World.World.A));
        var open = await TakeAsync(Manager, Received(World.World.A));
        Assert.True((await CloseAsync(Manager, closed, Today)).IsSuccess);

        World.Clock.Now = DocumentWorld.Start.AddYears(5).AddDays(-1);
        Assert.Equal(0, await SweepAsync());
        World.Clock.Now = DocumentWorld.Start.AddYears(5).AddDays(1);
        Assert.Equal(1, await SweepAsync());
        Assert.Equal(0, await SweepAsync());

        await using var db = World.OpenContext();
        var names = await db.Appeals.AsNoTracking().ToDictionaryAsync(static a => a.Id, static a => a.ApplicantName, Token);
        Assert.Null(names[closed]);
        Assert.Equal(Applicant, names[open]);
    }

    [Fact]
    public async Task A_legal_hold_keeps_the_applicant_until_it_is_lifted()
    {
        // Review R5-E04: a court asked for the letter, and five years later the name was erased.
        var letter = await ReceiveAsync("16");
        var id = await TakeAsync(Manager, Received(World.World.A));
        Assert.True((await Member(Manager).SendAsync(new LinkAppealFileCommand(id, letter, await AppealRevisionAsync(id)))).IsSuccess);
        Assert.True((await CloseAsync(Manager, id, Today)).IsSuccess);
        await using (var db = World.OpenContext())
        {
            db.LegalHolds.Add(new LegalHold(null, letter, "Судова справа", Manager.Id, World.Clock.Now));
            await db.SaveChangesAsync(Token);
        }

        World.Clock.Now = DocumentWorld.Start.AddYears(6);
        Assert.Equal(0, await SweepAsync());
        Assert.Equal(LegalHolds.HeldCode, (await EraseAsync(id)).Error?.Code);
        Assert.Equal(Applicant, (await CardAsync(Manager, id)).Applicant?.Name);

        await using (var db = World.OpenContext())
        {
            _ = await db.LegalHolds.ExecuteUpdateAsync(s => s.SetProperty(static h => h.LiftedAt, World.Clock.Now).SetProperty(static h => h.LiftedById, Manager.Id), Token);
        }

        Assert.Equal(1, await SweepAsync());
    }

    private static async Task<bool> HasDutyAsync(DocumentWorld.Session person)
        => await person.Get<IEnumerable<IPersonalDuties>>().Single(static d => d.Code == AppealDuties.DutyCode).HasAnyAsync(Token);

    private async Task StandInAsync(User absent, User substitute)
    {
        await using var db = World.OpenContext();
        db.Set<MemberAbsence>().Add(new MemberAbsence(absent.Id, substitute.Id, Today, Today.AddDays(5), null, absent.Id, World.Clock.Now));
        await db.SaveChangesAsync(Token);
    }

    private async Task<Result> EraseAsync(Guid id) => await Member(Manager).SendAsync(new EraseAppealApplicantCommand(id, await AppealRevisionAsync(id)));

    private async Task<int> SweepAsync()
    {
        await using var db = World.OpenContext();
        var server = World.As(Manager, db);
        var retention = new AppealRetention(db, server.Get<AppealDesk>(), server.Get<LegalHolds>(), server.Get<IAuditLogger>(), Options.Create(new AppealOptions()), World.Clock);
        return await retention.SweepAsync(Token);
    }
}
