using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Queries.ExportAppealReport;
using ODC.Modules.Documents.Appeals.Queries.GetAppealReport;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// The lists of appeals and the numbers of their report.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AppealReportTests(PostgresDatabase database) : AppealTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_report_counts_what_was_answered_in_time_late_and_not_yet()
    {
        await PrepareAsync();

        var report = (await Member(Manager).SendAsync(new GetAppealReportQuery(Today, Today))).Ok();

        Assert.Equal((4, 1, 1, 1, 1, 1), Numbers(report.Total));
        Assert.Equal((1, 1), (report.Collective, report.Repeated));
        var kinds = report.Sections.Single(static s => s.Dimension == AppealReportDimension.Kind).Rows;
        Assert.Equal((2, 0, 1, 1, 1, 0), Numbers(kinds.Single(static r => r.Name == "Запит на інформацію")));
        Assert.Equal((1, 1, 0, 0, 0, 0), Numbers(kinds.Single(static r => r.Name == "Заява")));
        Assert.Equal((1, 0, 0, 0, 0, 1), Numbers(kinds.Single(static r => r.Name == "Скарга")));
        Assert.All(report.Sections.Where(static s => s.Dimension != AppealReportDimension.Outcome), static s => Assert.Equal(4, s.Rows.Sum(static r => r.Received)));

        // The set aside have no outcome to count.
        Assert.Equal(3, report.Sections.Single(static s => s.Dimension == AppealReportDimension.Outcome).Rows.Sum(static r => r.Received));
        Assert.Equal(0, (await Member(Manager).SendAsync(new GetAppealReportQuery(Today.AddDays(1), Today.AddDays(9)))).Ok().Total.Received);
    }

    [Fact]
    public async Task A_report_counts_the_appeals_of_the_reader_s_units()
    {
        await PrepareAsync();
        _ = await TakeAsync(ManagerHr, Received(World.World.AHr));

        Assert.Equal(1, (await Member(ViewerHr).SendAsync(new GetAppealReportQuery(Today, Today.AddDays(9)))).Ok().Total.Received);
        Assert.Equal(5, (await Member(ViewerA).SendAsync(new GetAppealReportQuery(Today, Today.AddDays(9)))).Ok().Total.Received);
        Assert.Equal(ErrorType.Validation, (await Member(ViewerA).SendAsync(new GetAppealReportQuery(Today, Today.AddDays(-1)))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(ViewerA).SendAsync(new GetAppealReportQuery(Today, Today.AddYears(6)))).Failure());
    }

    [Fact]
    public async Task An_exported_report_is_audited_and_names_nobody()
    {
        await PrepareAsync();

        var file = (await Member(Manager).SendAsync(new ExportAppealReportQuery(RegisterFormat.Csv, Today, Today))).Ok();

        Assert.Equal("appeals-20261021-20261021.csv", file.FileName);
        using var reader = new StreamReader(file.Content);
        var text = await reader.ReadToEndAsync(Token);
        Assert.Contains("Запит на інформацію", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Applicant, text, StringComparison.Ordinal);
        Assert.Contains(AuditActions.AppealReportExported, World.Audit.Actions());
    }

    [Fact]
    public async Task Each_list_holds_its_appeals()
    {
        var (answered, overdue, anonymous, late) = await PrepareAsync();
        var controlled = await TakeAsync(Manager, Received(World.World.A) with { IsControlled = true });

        Assert.Equal([overdue, controlled], await IdsAsync(new AppealSearchRequestDto()));
        Assert.Equal([overdue], await IdsAsync(new AppealSearchRequestDto(AppealListView.Overdue)));
        Assert.Equal([controlled], await IdsAsync(new AppealSearchRequestDto(AppealListView.Controlled)));
        Assert.Equal(5, (await IdsAsync(new AppealSearchRequestDto(AppealListView.All))).Count);
        Assert.Equal([anonymous], await IdsAsync(new AppealSearchRequestDto(AppealListView.All, State: AppealState.NotConsidered)));
        Assert.Equivalent(new[] { overdue, late }, await IdsAsync(new AppealSearchRequestDto(AppealListView.All, Kind: AppealKind.InformationRequest)), strict: true);
        Assert.Equal([answered], await IdsAsync(new AppealSearchRequestDto(AppealListView.All, Search: "ЗА-2026/000001")));
    }

    private static (int Received, int InTime, int Late, int Pending, int Overdue, int NotConsidered) Numbers(AppealReportRowDto row)
        => (row.Received, row.InTime, row.Late, row.Pending, row.Overdue, row.NotConsidered);

    private async Task<List<Guid>> IdsAsync(AppealSearchRequestDto filter) => [.. (await ListAsync(Manager, filter)).Select(static a => a.Id)];

    /// <summary>
    /// Registers a statement answered at once, a request still waiting, an anonymous complaint and a request answered late, and
    /// lets nine days pass.
    /// </summary>
    /// <returns>The appeals.</returns>
    private async Task<(Guid Answered, Guid Overdue, Guid Anonymous, Guid Late)> PrepareAsync()
    {
        var answered = await TakeAsync(Manager, Received(World.World.A) with { IsCollective = true });
        var overdue = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest) with { IsRepeated = true });
        var anonymous = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.Complaint) with { IsAnonymous = true });
        var late = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest));
        Assert.True((await CloseAsync(Manager, answered, Today)).IsSuccess);
        Pass(TimeSpan.FromDays(9));
        Assert.True((await CloseAsync(Manager, late, Today.AddDays(9))).IsSuccess);
        return (answered, overdue, anonymous, late);
    }
}
