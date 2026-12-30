using ClosedXML.Excel;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Integrations.Exchange.Commands.ConfirmImport;
using ODC.Modules.Integrations.Exchange.Commands.MarkJobsSeen;
using ODC.Modules.Integrations.Exchange.Commands.OrderImport;
using ODC.Modules.Integrations.Exchange.Commands.RemoveJob;
using ODC.Modules.Integrations.Exchange.Queries.CountUnseenJobs;
using ODC.Modules.Integrations.Exchange.Queries.DownloadJobFile;
using ODC.Modules.Integrations.Exchange.Queries.ExportJobProblems;
using ODC.Modules.Integrations.Exchange.Queries.GetJob;
using ODC.Modules.Integrations.Exchange.Queries.ListJobs;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.UnitTests.Exchange;

/// <summary>
/// The addresses of one's own exports and imports, through the real pipeline: who sees which job, what is confirmed, given
/// up and downloaded, and the workbook of what to repair.
/// </summary>
public sealed class ExchangeTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The kind of the import of counterparties.
    /// </summary>
    private const string CounterpartiesKind = "documents.counterparties";

    /// <summary>
    /// What the owner of the jobs holds.
    /// </summary>
    private static readonly string[] Holding = [Permissions.Counterparties.Manage, Permissions.Users.Export];

    /// <summary>
    /// The keys that seal the orders, shared by every person's services.
    /// </summary>
    private readonly EphemeralDataProtectionProvider _keys = new();

    /// <summary>
    /// The organizations and people.
    /// </summary>
    private readonly TwoOrganizations _cabinet;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExchangeTests"/> class on emptied test databases.
    /// </summary>
    /// <param name="database">The databases.</param>
    public ExchangeTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _cabinet = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _cabinet.Dispose();

    [Fact]
    public async Task A_person_lists_only_their_own_jobs_newest_first_in_pages_and_by_direction()
    {
        var older = await AddExportAsync(_cabinet.HrA, ago: TimeSpan.FromHours(3));
        var newer = await AddImportAsync(_cabinet.HrA, ago: TimeSpan.FromHours(2));
        var newest = await AddExportAsync(_cabinet.HrA, ago: TimeSpan.FromHours(1));
        await AddExportAsync(_cabinet.EmployeeA, ago: TimeSpan.Zero);
        var mine = As(_cabinet.HrA);

        var all = (await mine.SendAsync(new ListJobsQuery())).Ok();
        Assert.Equal([newest.Id, newer.Id, older.Id], all.Items.Select(static j => j.Id));
        Assert.Equal(3, all.TotalCount);

        var second = (await mine.SendAsync(new ListJobsQuery(Page: 2, PageSize: 2))).Ok();
        Assert.Equal((older.Id, 3, 2), (Assert.Single(second.Items).Id, second.TotalCount, second.Page));

        var imports = (await mine.SendAsync(new ListJobsQuery(Direction: JobDirection.Import))).Ok();
        Assert.Equal(newer.Id, Assert.Single(imports.Items).Id);
        var exports = (await mine.SendAsync(new ListJobsQuery(Direction: JobDirection.Export))).Ok();
        Assert.Equal([newest.Id, older.Id], exports.Items.Select(static j => j.Id));
    }

    [Fact]
    public async Task Another_persons_job_is_unknown_to_an_administrator_too()
    {
        var job = await OrderAsync();
        var other = _cabinet.As(_cabinet.Admin, Configure);

        Assert.Equal(ErrorType.NotFound, (await other.SendAsync(new GetJobQuery(job))).Failure());
        Assert.Equal(ErrorType.NotFound, (await other.SendAsync(new ConfirmImportCommand(job))).Failure());
        Assert.Equal(ErrorType.NotFound, (await other.SendAsync(new RemoveJobCommand(job))).Failure());
        Assert.Equal(ErrorType.NotFound, (await other.SendAsync(new DownloadJobFileQuery(job))).Failure());
        Assert.Equal(ErrorType.NotFound, (await other.SendAsync(new ExportJobProblemsQuery(job))).Failure());
        Assert.Empty((await other.SendAsync(new ListJobsQuery())).Ok().Items);
    }

    [Fact]
    public async Task The_page_that_showed_how_jobs_ended_takes_them_out_of_the_count()
    {
        var ready = await AddExportAsync(_cabinet.HrA, ago: TimeSpan.FromHours(1), prepared: true);
        await AddExportAsync(_cabinet.HrA, ago: TimeSpan.Zero);
        var mine = As(_cabinet.HrA);
        Assert.Equal(1, (await mine.SendAsync(new CountUnseenJobsQuery())).Ok().Exports);

        // Another person counts and marks only their own.
        var other = As(_cabinet.EmployeeA);
        Assert.Equal(0, (await other.SendAsync(new CountUnseenJobsQuery())).Ok().Exports);
        Assert.True((await other.SendAsync(new MarkJobsSeenCommand([ready.Id]))).IsSuccess);
        Assert.True((await mine.SendAsync(new ListJobsQuery())).Ok().Items.Single(j => j.Id == ready.Id).IsNew);

        Assert.True((await mine.SendAsync(new MarkJobsSeenCommand([ready.Id, ready.Id]))).IsSuccess);
        Assert.Equal(0, (await mine.SendAsync(new CountUnseenJobsQuery())).Ok().Exports);
        Assert.DoesNotContain((await mine.SendAsync(new ListJobsQuery())).Ok().Items, static j => j.IsNew);
    }

    [Fact]
    public async Task An_order_waits_in_the_queue_and_the_same_request_key_gives_the_same_job()
    {
        var key = Guid.NewGuid();
        var mine = As(_cabinet.HrA);

        var first = (await mine.SendAsync(Order(key))).Ok();
        var again = (await mine.SendAsync(Order(key))).Ok();

        Assert.Equal((JobDirection.Import, CounterpartiesKind, JobState.Queued), (first.Direction, first.Kind, first.State));
        Assert.Equal("contractors.xlsx", first.FileName);
        Assert.Equal(first.Id, again.Id);
        Assert.Single(_cabinet.Files.Stored);
    }

    [Fact]
    public async Task An_unknown_kind_of_import_is_not_found()
    {
        var result = await As(_cabinet.HrA).SendAsync(new OrderImportCommand("nothing.here", Upload(), new Dictionary<string, string>(StringComparer.Ordinal), null));

        Assert.Equal(ErrorType.NotFound, result.Failure());
        Assert.Empty(_cabinet.Files.Stored);
    }

    [Fact]
    public async Task A_checked_import_without_problems_is_confirmed_once()
    {
        var job = await OrderAsync();
        await CheckAsync(job, new ImportOutcome(2, 2, 0, 0, false, []));
        var mine = As(_cabinet.HrA);

        var confirmed = (await mine.SendAsync(new ConfirmImportCommand(job))).Ok();

        Assert.Equal(JobState.Queued, confirmed.State);
        Assert.False(confirmed.CanConfirm);
        Assert.False(confirmed.CanCancel);
        Assert.Equal(JobDesk.NotConfirmableCode, (await mine.SendAsync(new ConfirmImportCommand(job))).Error?.Code);

        // Its data is being saved by now: it cannot be given up any more.
        Assert.Equal(JobDesk.ApplyingCode, (await mine.SendAsync(new RemoveJobCommand(job))).Error?.Code);
    }

    [Fact]
    public async Task An_import_with_problems_is_not_confirmed_and_its_workbook_says_what_to_repair()
    {
        var job = await OrderAsync();
        await CheckAsync(job, new ImportOutcome(2, 1, 0, 0, false, [new ImportProblem(3, "ТОВ Ромашка", "Код ЄДРПОУ вказано неправильно.")]));
        var mine = As(_cabinet.HrA);

        Assert.Equal(JobDesk.NotConfirmableCode, (await mine.SendAsync(new ConfirmImportCommand(job))).Error?.Code);
        var file = (await mine.SendAsync(new ExportJobProblemsQuery(job))).Ok();

        await using var content = file.Content;
        using var workbook = new XLWorkbook(content);
        var sheet = workbook.Worksheet(1);
        Assert.Equal(["Рядок", "Запис", "Що виправити"], sheet.Row(1).CellsUsed().Select(static c => c.GetString()));
        Assert.Equal(("3", "ТОВ Ромашка", "Код ЄДРПОУ вказано неправильно."), (sheet.Cell(2, 1).GetString(), sheet.Cell(2, 2).GetString(), sheet.Cell(2, 3).GetString()));
    }

    [Fact]
    public async Task A_job_without_problems_has_no_workbook_of_them()
    {
        var job = await OrderAsync();
        var mine = As(_cabinet.HrA);

        Assert.Equal(ErrorType.NotFound, (await mine.SendAsync(new ExportJobProblemsQuery(job))).Failure());
        await CheckAsync(job, new ImportOutcome(1, 1, 0, 0, false, []));
        Assert.Equal(ErrorType.NotFound, (await mine.SendAsync(new ExportJobProblemsQuery(job))).Failure());
    }

    [Fact]
    public async Task A_removed_job_is_cancelled_and_its_file_deleted()
    {
        var job = await OrderAsync();
        await CheckAsync(job, new ImportOutcome(1, 1, 0, 0, false, []));
        var mine = As(_cabinet.HrA);

        Assert.True((await mine.SendAsync(new RemoveJobCommand(job))).IsSuccess);
        Assert.True((await mine.SendAsync(new RemoveJobCommand(job))).IsSuccess);

        var kept = await _cabinet.Db.Set<BackgroundJob>().AsNoTracking().SingleAsync(j => j.Id == job, Token);
        Assert.Equal((JobState.Cancelled, (string?)null), (kept.State, kept.SourceStorageKey));
        Assert.Empty(_cabinet.Files.Stored);
    }

    [Fact]
    public async Task A_file_that_is_not_ready_or_whose_time_is_over_is_not_given()
    {
        var waiting = await AddExportAsync(_cabinet.HrA, ago: TimeSpan.Zero);
        var expired = await AddExportAsync(_cabinet.HrA, ago: TimeSpan.FromDays(5), prepared: true);
        var import = await AddImportAsync(_cabinet.HrA, ago: TimeSpan.Zero);
        var mine = As(_cabinet.HrA);

        foreach (var job in new[] { waiting.Id, expired.Id, import.Id })
        {
            Assert.Equal(JobDesk.FileUnavailableCode, (await mine.SendAsync(new DownloadJobFileQuery(job))).Error?.Code);
        }
    }

    [Fact]
    public async Task A_file_needs_the_permission_of_its_export_and_a_seal_that_matches_its_row()
    {
        var job = await AddExportAsync(_cabinet.HrA, ago: TimeSpan.Zero, prepared: true);

        var without = _cabinet.As(_cabinet.HrA, [], Configure);
        Assert.Equal(ErrorType.Forbidden, (await without.SendAsync(new DownloadJobFileQuery(job.Id))).Failure());

        // The seal of the row was not made by the cabinet: nothing is given.
        Assert.Equal(JobDesk.FileUnavailableCode, (await As(_cabinet.HrA).SendAsync(new DownloadJobFileQuery(job.Id))).Error?.Code);
    }

    /// <summary>
    /// Makes an upload that begins like a workbook.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Upload()
    {
        byte[] bytes = [0x50, 0x4B, 0x03, 0x04, 0, 0, 0, 0];
        return new FileUpload(new MemoryStream(bytes), "contractors.xlsx", "application/octet-stream", bytes.Length);
    }

    /// <summary>
    /// Makes the order of an import of counterparties.
    /// </summary>
    /// <param name="requestKey">The key of the request.</param>
    /// <returns>The command.</returns>
    private static OrderImportCommand Order(Guid? requestKey = null)
        => new(CounterpartiesKind, Upload(), new Dictionary<string, string>(StringComparer.Ordinal), requestKey);

    /// <summary>
    /// The services of a person who holds what the jobs need.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user) => _cabinet.As(user, Holding, Configure);

    /// <summary>
    /// Adds the background jobs to the services, with the keys of the class.
    /// </summary>
    /// <param name="services">The services.</param>
    private void Configure(IServiceCollection services)
    {
        services.AddJobs(new ConfigurationBuilder().Build());
        services.AddSingleton<IDataProtectionProvider>(_keys);
        services.AddSingleton<SpreadsheetLane>();
        services.AddSingleton<ITableReader, LocalTableReader>();
    }

    /// <summary>
    /// Orders an import of counterparties as the owner.
    /// </summary>
    /// <returns>The identifier of the job.</returns>
    private async Task<Guid> OrderAsync() => (await As(_cabinet.HrA).SendAsync(Order())).Ok().Id;

    /// <summary>
    /// Records what the check of an import found, as the worker does.
    /// </summary>
    /// <param name="jobId">The job.</param>
    /// <param name="outcome">What was found.</param>
    /// <returns>A task.</returns>
    private async Task CheckAsync(Guid jobId, ImportOutcome outcome)
    {
        var seals = As(_cabinet.HrA).Get<JobSeals>();
        var job = await _cabinet.Db.Set<BackgroundJob>().SingleAsync(j => j.Id == jobId, Token);
        var now = DateTimeOffset.UtcNow;
        job.Checked(seals.ProtectReport(_cabinet.A.Id, job.Id, JobJson.WriteReport(outcome)), outcome.Problems.Count, now, now.AddHours(24));
        await _cabinet.Db.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Writes a row of an export of the users, past the desk.
    /// </summary>
    /// <param name="owner">Whose it is.</param>
    /// <param name="ago">How long ago it was ordered.</param>
    /// <param name="prepared">Whether its file is ready, with a seal the cabinet did not make.</param>
    /// <returns>The job.</returns>
    private async Task<BackgroundJob> AddExportAsync(User owner, TimeSpan ago, bool prepared = false)
    {
        var moment = DateTimeOffset.UtcNow - ago;
        var job = new BackgroundJob(Guid.CreateVersion7(), JobDirection.Export, "people.users", 1, owner.Id, "uk", "Xlsx", null, "parameters", "seal", moment);
        if (prepared)
        {
            job.Prepared(new StoredBlob($"jobs/{job.Id:N}", 3, "sha"), "users.xlsx", "application/octet-stream", "seal", moment, moment.AddDays(1));
        }

        _cabinet.Db.Add(job);
        await _cabinet.Db.SaveChangesAsync(Token);
        return job;
    }

    /// <summary>
    /// Writes a row of a queued import, past the desk.
    /// </summary>
    /// <param name="owner">Whose it is.</param>
    /// <param name="ago">How long ago it was ordered.</param>
    /// <returns>The job.</returns>
    private async Task<BackgroundJob> AddImportAsync(User owner, TimeSpan ago)
    {
        var job = new BackgroundJob(Guid.CreateVersion7(), JobDirection.Import, CounterpartiesKind, 1, owner.Id, "uk", null, null, "parameters", "seal", DateTimeOffset.UtcNow - ago);
        _cabinet.Db.Add(job);
        await _cabinet.Db.SaveChangesAsync(Token);
        return job;
    }
}
