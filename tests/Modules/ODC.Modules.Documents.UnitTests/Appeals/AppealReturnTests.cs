using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Commands.CloseAppeal;
using ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;
using ODC.Modules.Documents.Appeals.Commands.PlanAppealReturn;
using ODC.Modules.Documents.Appeals.Commands.RegisterAppeal;
using ODC.Modules.Documents.Appeals.Commands.ReopenAppeal;
using ODC.Modules.Documents.Appeals.Commands.ReturnAppeal;
using ODC.Modules.Documents.Appeals.Commands.SetAsideAppeal;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Queries.GetAppealReport;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// Appeals that are not answered on their merits: returned to the applicant to be corrected, or left without consideration.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AppealReturnTests(PostgresDatabase database) : AppealTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// What the applicant is told.
    /// </summary>
    private const string Explanation = "Немає підпису. Підпишіть звернення і надішліть його ще раз.";

    [Fact]
    public async Task A_returned_appeal_is_closed_and_the_corrected_one_names_it()
    {
        var id = await TakeAsync(Manager, Received(World.World.A) with { ReturnPlanned = AppealReturnReason.Improper });
        var planned = await CardAsync(Manager, id);
        Assert.Equal(AppealState.Registered, planned.State);
        Assert.Equal((AppealReturnReason.Improper, Today.AddDays(10)), (planned.Return!.Reason, planned.Return.ReturnBy));
        Assert.Null(planned.Return.ReturnedOn);
        Assert.Equal((Today.AddDays(10), Today.AddDays(5)), (planned.Rights.ReturnImproperBy!.Value, planned.Rights.ReturnIncompleteBy!.Value));

        // The tenth day is still in time.
        Pass(TimeSpan.FromDays(10));
        Assert.True((await ReturnAsync(id, AppealReturnReason.Improper, Today.AddDays(10))).IsSuccess);

        var card = await CardAsync(Manager, id);
        Assert.Equal((AppealState.Returned, AppealOutcome.Returned, Today.AddDays(10)), (card.State, card.Outcome!.Value, card.Return!.ReturnedOn!.Value));
        Assert.True(card.IsInTime);
        Assert.NotNull(card.ClosedAt);
        Assert.Contains(AuditActions.AppealReturned, World.Audit.Actions());

        var corrected = await CardAsync(Manager, await TakeAsync(Manager, Received(World.World.A) with { ReceivedOn = Today.AddDays(10), PreviousAppealId = id }));
        Assert.Equal((id, card.Index), (corrected.PreviousAppeal!.Id, corrected.PreviousAppeal.Index));
        Assert.Equal(new DateOnly(2026, 11, 30), corrected.DueOn);
    }

    [Fact]
    public async Task A_late_return_is_written_down_and_counted_late()
    {
        var improper = await TakeAsync(Manager, Received(World.World.A));
        var incomplete = await TakeAsync(Manager, Received(World.World.A));
        Pass(TimeSpan.FromDays(6));

        Assert.True((await ReturnAsync(improper, AppealReturnReason.Improper, Today.AddDays(6))).IsSuccess);
        Assert.True((await ReturnAsync(incomplete, AppealReturnReason.MissingData, Today.AddDays(6))).IsSuccess);

        Assert.True((await CardAsync(Manager, improper)).IsInTime);
        Assert.False((await CardAsync(Manager, incomplete)).IsInTime);
        var total = (await Member(Manager).SendAsync(new GetAppealReportQuery(Today, Today))).Ok().Total;
        Assert.Equal((2, 1, 1, 0), (total.Received, total.InTime, total.Late, total.Pending));
    }

    [Fact]
    public async Task A_return_needs_an_open_appeal_a_day_that_was_and_an_explanation()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var request = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest));

        Assert.Equal(ErrorType.Validation, (await ReturnAsync(request, AppealReturnReason.Improper, Today)).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(Manager).SendAsync(new PlanAppealReturnCommand(request, AppealReturnReason.MissingData, await AppealRevisionAsync(request)))).Failure());
        Assert.Null((await CardAsync(Manager, request)).Rights.ReturnImproperBy);
        Assert.Equal(ErrorType.Validation, (await ReturnAsync(id, AppealReturnReason.Improper, Today.AddDays(1))).Failure());
        Assert.Equal(ErrorType.Validation, (await ReturnAsync(id, AppealReturnReason.Improper, Today.AddDays(-1))).Failure());
        Assert.Equal(ErrorType.Validation, (await ReturnAsync(id, AppealReturnReason.Improper, Today, " ")).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(Manager).SendAsync(new CloseAppealCommand(id, AppealOutcome.Returned, Today, "Поштою", await AppealRevisionAsync(id)))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(Manager).SendAsync(new RegisterAppealCommand(Received(World.World.A) with { PreviousAppealId = Guid.NewGuid() }))).Failure());

        // Another registrar's appeal is not there for them, and a stale card decides nothing.
        Assert.Equal(ErrorType.NotFound, (await Member(ManagerHr).SendAsync(new ReturnAppealCommand(id, AppealReturnReason.Improper, Today, Explanation, 1))).Failure());
        var shown = await AppealRevisionAsync(id);
        Assert.True((await AssignAsync(Manager, id, World.World.A, World.ReaderA)).IsSuccess);
        Assert.Equal(ErrorType.Conflict, (await Member(Manager).SendAsync(new ReturnAppealCommand(id, AppealReturnReason.Improper, Today, Explanation, shown))).Failure());

        Assert.True((await ReturnAsync(id, AppealReturnReason.Improper, Today)).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await ReturnAsync(id, AppealReturnReason.Improper, Today)).Failure());
    }

    [Fact]
    public async Task A_returned_appeal_is_taken_back_to_work_and_the_plan_is_taken_off()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        Assert.True((await Member(Manager).SendAsync(new PlanAppealReturnCommand(id, AppealReturnReason.MissingData, await AppealRevisionAsync(id)))).IsSuccess);
        Assert.Equal(Today.AddDays(5), (await CardAsync(Manager, id)).Return!.ReturnBy);
        Assert.True((await Member(Manager).SendAsync(new PlanAppealReturnCommand(id, null, await AppealRevisionAsync(id)))).IsSuccess);
        Assert.Null((await CardAsync(Manager, id)).Return);

        Assert.True((await ReturnAsync(id, AppealReturnReason.Improper, Today)).IsSuccess);
        Assert.True((await Member(Manager).SendAsync(new ReopenAppealCommand(id, "Повернули помилково", await AppealRevisionAsync(id)))).IsSuccess);

        var card = await CardAsync(Manager, id);
        Assert.Equal((AppealState.Registered, new DateOnly(2026, 11, 21)), (card.State, card.DueOn));
        Assert.Null(card.Return);
        Assert.Null(card.FinishBy);
        Assert.Null(card.IsInTime);
    }

    [Fact]
    public async Task Erasing_the_applicant_removes_the_explanation_of_the_return()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        Assert.True((await ReturnAsync(id, AppealReturnReason.Improper, Today)).IsSuccess);
        Assert.Contains((await CardAsync(Manager, id)).Timeline, static a => a.Note == Explanation);

        Assert.True((await Member(Manager).SendAsync(new EraseAppealApplicantCommand(id, await AppealRevisionAsync(id)))).IsSuccess);

        await using var db = World.OpenContext();
        var erased = await db.Appeals.AsNoTracking().Include(static a => a.Actions).SingleAsync(a => a.Id == id, Token);
        Assert.All(erased.Actions, static a => Assert.Null(a.Note));
        Assert.Equal(AppealReturnReason.Improper, erased.ReturnReason);
    }

    [Fact]
    public async Task A_repeated_appeal_is_set_aside_only_after_an_answer_to_the_earlier_one()
    {
        var first = await TakeAsync(Manager, Received(World.World.A));
        Pass(TimeSpan.FromMinutes(1));
        var second = await TakeAsync(Manager, Received(World.World.A));

        Assert.Equal(ErrorType.Validation, (await SetAsideAsync(second, AppealSetAsideReason.Repeated, null)).Failure());
        Assert.Equal(ErrorType.Validation, (await SetAsideAsync(second, AppealSetAsideReason.Repeated, first)).Failure());
        Assert.True((await CloseAsync(Manager, first, Today)).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await SetAsideAsync(second, AppealSetAsideReason.Repeated, second)).Failure());
        Assert.Equal(ErrorType.Validation, (await SetAsideAsync(second, AppealSetAsideReason.Repeated, Guid.NewGuid())).Failure());
        Assert.True((await SetAsideAsync(second, AppealSetAsideReason.Repeated, first)).IsSuccess);

        var card = await CardAsync(Manager, second);
        Assert.Equal((AppealState.NotConsidered, first), (card.State, card.PreviousAppeal!.Id));
        Assert.Equal((AppealSetAsideReason.Repeated, "Директор", Today, Today), (card.SetAside!.Reason, card.SetAside.DecidedBy, card.SetAside.DecidedOn!.Value, card.SetAside.InformedOn!.Value));
        Assert.Null(card.IsInTime);
        Assert.True(card.Rights.CanReopen);
        Assert.Contains(AuditActions.AppealSetAside, World.Audit.Actions());

        Assert.True((await Member(Manager).SendAsync(new ReopenAppealCommand(second, "Нові обставини", card.Revision))).IsSuccess);
        var again = await CardAsync(Manager, second);
        Assert.Equal(AppealState.Registered, again.State);
        Assert.Null(again.SetAside);
    }

    [Fact]
    public async Task Only_a_complaint_is_set_aside_as_a_late_one_and_nothing_as_anonymous_later()
    {
        var statement = await TakeAsync(Manager, Received(World.World.A));
        var complaint = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.Complaint));
        var request = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest));

        Assert.Equal(ErrorType.Validation, (await SetAsideAsync(statement, AppealSetAsideReason.LateComplaint, null)).Failure());
        Assert.Equal(ErrorType.Validation, (await SetAsideAsync(complaint, AppealSetAsideReason.Anonymous, null)).Failure());
        Assert.Equal(ErrorType.Validation, (await SetAsideAsync(request, AppealSetAsideReason.LateComplaint, null)).Failure());
        Assert.False((await CardAsync(Manager, request)).Rights.CanSetAside);
        Assert.True((await SetAsideAsync(complaint, AppealSetAsideReason.LateComplaint, null)).IsSuccess);
        Assert.Equal(1, (await Member(Manager).SendAsync(new GetAppealReportQuery(Today, Today))).Ok().Total.NotConsidered);
    }

    private async Task<Result> ReturnAsync(Guid id, AppealReturnReason reason, DateOnly day, string explanation = Explanation)
        => await Member(Manager).SendAsync(new ReturnAppealCommand(id, reason, day, explanation, await AppealRevisionAsync(id)));

    private async Task<Result> SetAsideAsync(Guid id, AppealSetAsideReason reason, Guid? previous)
        => await Member(Manager).SendAsync(new SetAsideAppealCommand(id, new AppealSettingAside(reason, "Директор", Today, Today, "Відповідь уже надано.", previous), await AppealRevisionAsync(id)));
}
