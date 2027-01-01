using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// One attempt of a job in the worker: an export from the order to its encrypted file, an import that saves only what its
/// owner confirmed, what is tried again and what is not, how a running job is broken off, and that the rights of the person
/// are asked for again before, during and after the work.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class JobRunnerTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The beginning of the line about a forged row.
    /// </summary>
    private const string Alarm = "does not match its sealed order";

    /// <summary>
    /// A kind only a worker of a newer version knows.
    /// </summary>
    private const string Newer = "newer.kind";

    /// <summary>
    /// How long a test waits for something that happens at once.
    /// </summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The lanes of a consumer that looks for exports first.
    /// </summary>
    private static readonly JobLane[] ExportsFirst = [JobLane.Exports, JobLane.Imports];

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_export_ends_with_an_encrypted_file_of_its_owner()
    {
        using var world = new JobWorld(database);
        var person = world.People.HrA;
        var id = await world.OrderExportAsync(person, "Коваль");

        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal(JobState.Succeeded, job.State);
        Assert.Equal(["Коваль"], world.Script.Exports);
        Assert.Equal("people.xlsx", job.ResultName);
        Assert.Equal(JobScript.FileText.Length, job.ResultSize);
        Assert.StartsWith("jobs/", job.ResultStorageKey, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromHours(72), job.ExpiresAt - job.FinishedAt);
        Assert.Null(job.LeaseToken);

        // What was searched for goes with the order.
        Assert.Empty(job.Parameters);
        Assert.Empty(job.OrderSeal);

        var stored = await world.ReadRawAsync(Assert.Single(world.StoredFiles()));
        Assert.Equal("ODC3", Encoding.ASCII.GetString(stored, 0, 4));
        Assert.DoesNotContain(JobScript.FileText, Encoding.Latin1.GetString(stored), StringComparison.Ordinal);

        var entry = Assert.Single(await world.AuditAsync(AuditActions.JobFilePrepared));
        Assert.Equal(((Guid?)person.Id, JobWorld.Address, JobWorld.Browser), (entry.UserId, entry.IpAddress, entry.UserAgent));
        Assert.Equal(id.ToString(), entry.EntityId);
        Assert.DoesNotContain("Коваль", entry.Details, StringComparison.Ordinal);

        var (users, method, arguments) = Assert.Single(world.Live.Sent);
        Assert.Equal([person.Id], users);
        Assert.Equal((JobRunner.ChangedMessage, (object?)id), (method, Assert.Single(arguments)));
    }

    [Fact]
    public async Task An_export_is_prepared_as_the_person_in_the_quick_lane_first()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        (Guid? User, bool MayExport, bool MayManageRoles, bool IsLarge, string Culture) seen = default;
        world.Script.Export = (services, _) =>
        {
            var user = services.GetRequiredService<ICurrentUser>();
            seen = (user.Id, user.Has(Permissions.Users.Export), user.Has(Permissions.Roles.Manage), services.GetRequiredService<ReportLimits>().IsLarge, CultureInfo.CurrentUICulture.Name);
            return Task.FromResult(JobScript.File());
        };

        await world.RunNextAsync(JobLane.Exports);

        Assert.Equal(((Guid?)world.People.HrA.Id, true, false, false, "uk-UA"), seen);
    }

    [Fact]
    public async Task A_long_export_goes_over_to_the_large_lane_and_is_made_there()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = static (services, _) => Task.FromResult(services.GetRequiredService<ReportLimits>().IsLarge ? JobScript.File() : ReportLimits.TooLarge());

        var moved = await world.RunNextAsync(JobLane.Exports);

        // Its owner sees that it waits, never a refusal, and the attempt that found it out does not count.
        Assert.Equal((id, JobState.Queued, JobLane.LargeExports, 0), (moved.Id, moved.State, moved.Lane, moved.Attempts));
        Assert.Null(moved.Error);
        Assert.NotEmpty(moved.OrderSeal);
        Assert.Null(await world.ClaimAsync(JobLane.Exports));

        var made = await world.RunNextAsync(JobLane.LargeExports);
        Assert.Equal((id, JobState.Succeeded, "people.xlsx"), (made.Id, made.State, made.ResultName));
    }

    [Fact]
    public async Task Only_a_job_that_took_long_tells_its_owner()
    {
        using var world = new JobWorld(database);
        await world.PreparedExportAsync(world.People.HrA);
        Assert.Empty(world.Finished.Events);

        var id = await world.OrderExportAsync(world.People.HrA);
        await AgeAsync(world, id, TimeSpan.FromMinutes(1));
        await world.RunNextAsync(JobLane.Exports);

        Assert.Equal([new JobFinished(id, world.People.HrA.Id, JobDirection.Export, JobWorld.Kind, JobOutcome.Succeeded)], world.Finished.Events);
    }

    [Fact]
    public async Task A_slow_import_tells_that_it_waits_that_it_is_saved_and_that_it_failed()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderImportAsync(world.People.HrA);
        await AgeAsync(world, id, TimeSpan.FromMinutes(1));
        await world.RunNextAsync(JobLane.Imports);
        (await world.ConfirmAsync(world.People.HrA, id)).Ok();
        await AgeConfirmationAsync(world, id, TimeSpan.FromMinutes(1));
        await world.RunNextAsync(JobLane.Imports);
        var failed = await world.OrderImportAsync(world.People.HrA);
        await AgeAsync(world, failed, TimeSpan.FromMinutes(1));
        world.Script.Import = static (_, _, _) => Task.FromResult<Result<ImportOutcome>>(Error.Validation("no"));
        await world.RunNextAsync(JobLane.Imports);

        Assert.Equal([(id, JobOutcome.AwaitingConfirmation), (id, JobOutcome.Succeeded), (failed, JobOutcome.Failed)], world.Finished.Events.Select(static e => (e.JobId, e.Outcome)));
    }

    [Fact]
    public async Task An_import_is_checked_then_confirmed_then_saved()
    {
        using var world = new JobWorld(database);
        var person = world.People.HrA;
        var id = await world.OrderImportAsync(person);

        var checkedJob = await world.RunNextAsync(JobLane.Imports);
        Assert.Equal(JobState.AwaitingConfirmation, checkedJob.State);
        Assert.Equal([(false, JobWorld.Sheet)], world.Script.Imports);
        Assert.Equal(TimeSpan.FromHours(24), checkedJob.ExpiresAt - checkedJob.FinishedAt);
        Assert.DoesNotContain("Created", checkedJob.Report, StringComparison.OrdinalIgnoreCase);

        // The worker saves nothing until its owner looked at the report.
        Assert.Null(await world.ClaimAsync(JobLane.Imports));
        var shown = (await world.AtDeskAsync(person, desk => desk.FindAsync(id, Token))).Ok();
        Assert.True(shown.CanConfirm);
        Assert.Equal((2, 1, 1, false), (shown.Report!.Rows, shown.Report.Created, shown.Report.Updated, shown.Report.Applied));

        var confirmed = (await world.ConfirmAsync(person, id)).Ok();
        Assert.Equal((JobState.Queued, false, false), (confirmed.State, confirmed.CanCancel, confirmed.CanConfirm));
        var saved = await world.RunNextAsync(JobLane.Imports);

        Assert.Equal(JobState.Succeeded, saved.State);
        Assert.Equal([(false, JobWorld.Sheet), (true, JobWorld.Sheet)], world.Script.Imports);
        Assert.True((await world.AtDeskAsync(person, desk => desk.FindAsync(id, Token))).Ok().Report!.Applied);

        // The table of the people is not needed any more.
        Assert.Null(saved.SourceStorageKey);
        Assert.Empty(world.StoredFiles());
        Assert.Equal(person.Id, Assert.Single(await world.AuditAsync(AuditActions.JobImportConfirmed)).UserId);
    }

    [Fact]
    public async Task An_import_with_problems_cannot_be_confirmed()
    {
        using var world = new JobWorld(database);
        world.Script.Import = static (_, applies, _) => Task.FromResult(JobScript.Outcome(applies, new ImportProblem(2, "one@example.com", "no such unit")));
        var id = await world.CheckedImportAsync(world.People.HrA);

        var shown = (await world.AtDeskAsync(world.People.HrA, desk => desk.FindAsync(id, Token))).Ok();
        Assert.False(shown.CanConfirm);
        Assert.Equal(new ImportProblem(2, "one@example.com", "no such unit"), Assert.Single(shown.Report!.Problems));
        var refused = await world.ConfirmAsync(world.People.HrA, id);

        Assert.Equal(JobDesk.NotConfirmableCode, refused.Error?.Code);
        Assert.Null(await world.ClaimAsync(JobLane.Imports));
        Assert.DoesNotContain(world.Script.Imports, static i => i.Applies);
    }

    [Fact]
    public async Task An_import_that_no_longer_fits_when_it_is_saved_goes_back_to_its_owner()
    {
        using var world = new JobWorld(database);
        var id = await world.CheckedImportAsync(world.People.HrA);
        (await world.ConfirmAsync(world.People.HrA, id)).Ok();
        world.Script.Import = static (_, _, _) => Task.FromResult(JobScript.Outcome(applied: false, new ImportProblem(1, null, "taken meanwhile")));

        var job = await world.RunNextAsync(JobLane.Imports);

        Assert.Equal(JobState.AwaitingConfirmation, job.State);
        Assert.Null(job.ConfirmedAt);
        Assert.Null(job.ConfirmationSeal);
        Assert.Equal(1, job.ProblemCount);
        Assert.NotNull(job.SourceStorageKey);
    }

    [Fact]
    public async Task A_service_that_does_not_answer_is_waited_for_without_an_attempt()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = static (_, _) => throw new StorageUnavailableException("The storage is away.");

        var first = await world.RunNextAsync(JobLane.Exports);
        await AssertWaitsAsync(world, first, postponed: 1, TimeSpan.FromSeconds(15));
        await world.MakeDueAsync();
        await AssertWaitsAsync(world, await world.RunNextAsync(JobLane.Exports), postponed: 2, TimeSpan.FromSeconds(30));

        // One that says itself when to come back is not asked earlier.
        world.Script.Export = static (_, _) => Task.FromResult<Result<DownloadableFile>>(new Error("processing_unavailable", "later", ErrorType.Unavailable) { RetryAfter = TimeSpan.FromMinutes(7) });
        await world.MakeDueAsync();
        await AssertWaitsAsync(world, await world.RunNextAsync(JobLane.Exports), postponed: 3, TimeSpan.FromMinutes(7));

        world.Script.Export = static (_, _) => Task.FromResult(JobScript.File());
        await world.MakeDueAsync();
        Assert.Equal(JobState.Succeeded, (await world.RunNextAsync(JobLane.Exports)).State);
        Assert.Equal(id.ToString(), Assert.Single(await world.AuditAsync(AuditActions.JobFilePrepared)).EntityId);
    }

    [Fact]
    public async Task A_service_that_does_not_answer_for_a_day_ends_the_job()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        await AgeAsync(world, id, TimeSpan.FromHours(25));
        world.Script.Export = static (_, _) => throw new StorageUnavailableException("The storage is away.");

        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal(JobState.Failed, job.State);
        Assert.NotNull(job.Error);
    }

    [Fact]
    public async Task A_refusal_is_final_and_told_as_it_is()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = static (_, _) => Task.FromResult<Result<DownloadableFile>>(Error.Validation("too many rows"));
        var refused = await world.RunNextAsync(JobLane.Exports);

        await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = static (_, _) => throw new DomainException("a rule");
        var broken = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal((JobState.Failed, "too many rows"), (refused.State, refused.Error));
        Assert.Equal((JobState.Failed, "a rule"), (broken.State, broken.Error));
        Assert.Empty(world.StoredFiles());
        Assert.Null(await world.ClaimAsync(JobLane.Exports));
    }

    [Fact]
    public async Task An_error_of_the_cabinet_is_tried_three_times_and_not_quoted()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = static (_, _) => throw new InvalidOperationException("an inner detail");

        var first = await world.RunNextAsync(JobLane.Exports);
        await world.MakeDueAsync();
        var second = await world.RunNextAsync(JobLane.Exports);
        await world.MakeDueAsync();
        var third = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal((JobState.Queued, 1), (first.State, first.Attempts));
        Assert.Equal((JobState.Queued, 2), (second.State, second.Attempts));
        Assert.Equal((JobState.Failed, 3), (third.State, third.Attempts));
        Assert.DoesNotContain("an inner detail", third.Error, StringComparison.Ordinal);
        Assert.Equal(3, world.Script.Exports.Count);
    }

    [Fact]
    public async Task A_job_whose_workers_died_three_times_is_not_run_once_more()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        for (var death = 0; death < BackgroundJob.MaxAttempts; death++)
        {
            Assert.NotNull(await world.ClaimAsync(JobLane.Exports));
            await world.SqlAsync($"UPDATE background_jobs SET leased_until = clock_timestamp() - interval '1 second' WHERE id = {id}");
        }

        Assert.Equal(JobState.Failed, (await world.RunNextAsync(JobLane.Exports)).State);
        Assert.Empty(world.Script.Exports);
    }

    [Fact]
    public async Task An_order_of_another_version_of_the_parameters_is_ordered_again()
    {
        using var world = new JobWorld(database);
        (await world.TryOrderExportAsync(world.People.HrA, kind: new ReportJobKind<JobSheetQuery>(JobWorld.Kind, 2))).Ok();
        var outdated = await world.RunNextAsync(JobLane.Exports);

        // The version was forgotten: the parameters themselves do not read any more.
        (await world.ActAsync(world.People.HrA, services => services.GetRequiredService<JobOrders>()
            .AddAsync(world.Get<JobKinds>().FindReport(typeof(JobSheetQuery))!, """{"search":null,"dropped":1}""", "xlsx", null, steppedUp: false, null, Token))).Ok();
        var unreadable = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal((JobState.Failed, JobState.Failed), (outdated.State, unreadable.State));
        Assert.Contains("Замовте ще раз", outdated.Error, StringComparison.Ordinal);
        Assert.Equal(outdated.Error, unreadable.Error);
        Assert.Empty(world.Script.Exports);
        Assert.DoesNotContain(world.RunnerLog.Messages, static m => m.Contains(Alarm, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_kind_of_a_newer_worker_stays_in_the_queue_for_it()
    {
        using var world = new JobWorld(database);
        var id = (await world.TryOrderExportAsync(world.People.HrA, kind: new ReportJobKind<JobSheetQuery>(Newer, 1))).Ok().Id;
        Assert.Null(await world.ClaimAsync(JobLane.Exports));

        // The newer worker took it and died; this one gets it with the expired lease.
        Assert.NotNull(await world.InStoreAsync(store => store.ClaimAsync(JobLane.Exports, [Newer], Token)));
        await world.SqlAsync($"UPDATE background_jobs SET leased_until = clock_timestamp() - interval '1 second' WHERE id = {id}");
        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal((JobState.Queued, 1), (job.State, job.Attempts));
        Assert.Null(await world.ClaimAsync(JobLane.Exports));
        Assert.Equal(id, (await world.InStoreAsync(store => store.ClaimAsync(JobLane.Exports, [Newer], Token)))?.Id);
    }

    [Fact]
    public async Task A_running_export_is_broken_off_once_its_owner_cancels_it()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        var run = await BeginEndlessAsync(world, Token);

        Assert.True((await world.AtDeskAsync(world.People.HrA, desk => desk.RemoveAsync(id, Token))).IsSuccess);
        Assert.NotNull((await world.JobAsync(id)).CancelRequestedAt);
        world.Time.Advance(TimeSpan.FromMinutes(1));
        var job = await run.WaitAsync(Limit, Token);

        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Empty(world.StoredFiles());
        Assert.Single(await world.AuditAsync(AuditActions.JobCancelled));
    }

    [Fact]
    public async Task An_export_cancelled_right_before_its_end_leaves_no_file()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = async (_, _) =>
        {
            // The owner cancels while the file is being prepared; the work ends before the next renewal of the lease.
            await world.SqlAsync($"UPDATE background_jobs SET cancel_requested_at = clock_timestamp() WHERE id = {id}");
            return JobScript.File();
        };

        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Empty(world.StoredFiles());
    }

    [Fact]
    public async Task An_import_cancelled_right_before_the_end_of_its_check_waits_for_no_confirmation()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderImportAsync(world.People.HrA);
        world.Script.Import = async (_, applies, _) =>
        {
            await world.SqlAsync($"UPDATE background_jobs SET cancel_requested_at = clock_timestamp() WHERE id = {id}");
            return JobScript.Outcome(applies);
        };

        var job = await world.RunNextAsync(JobLane.Imports);

        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Empty(world.StoredFiles());
    }

    [Fact]
    public async Task A_stop_of_the_worker_gives_the_job_back_without_an_attempt()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var run = await BeginEndlessAsync(world, stopping.Token);

        await stopping.CancelAsync();
        var job = await run.WaitAsync(Limit, Token);

        Assert.Equal((JobState.Queued, 0), (job.State, job.Attempts));
        Assert.Equal(id, (await world.ClaimAsync(JobLane.Exports))?.Id);
    }

    [Fact]
    public async Task A_maintenance_gives_the_job_back_without_an_attempt()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        var run = await BeginEndlessAsync(world, Token);

        world.BeginMaintenance();
        world.Time.Advance(TimeSpan.FromMinutes(1));
        var job = await run.WaitAsync(Limit, Token);

        Assert.Equal((JobState.Queued, 0), (job.State, job.Attempts));
        Assert.Null(job.LeaseToken);
    }

    [Fact]
    public async Task A_job_beyond_the_longest_duration_fails()
    {
        using var world = new JobWorld(database, static o => o.MaxDuration = TimeSpan.FromMinutes(30));
        await world.OrderExportAsync(world.People.HrA);
        var run = await BeginEndlessAsync(world, Token);

        world.Time.Advance(TimeSpan.FromMinutes(30));
        var job = await run.WaitAsync(Limit, Token);

        Assert.Equal(JobState.Failed, job.State);
        Assert.Contains("задовго", job.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_prepared_after_the_lease_was_lost_is_thrown_away()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        var other = Guid.NewGuid();
        world.Script.Export = async (_, _) =>
        {
            await world.SqlAsync($"UPDATE background_jobs SET lease_token = {other} WHERE id = {id}");
            return JobScript.File();
        };

        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal((JobState.Running, (Guid?)other), (job.State, job.LeaseToken));
        Assert.Null(job.ResultStorageKey);
        Assert.Empty(world.StoredFiles());
        Assert.Empty(await world.AuditAsync(AuditActions.JobFilePrepared));
    }

    [Fact]
    public async Task An_organization_suspended_meanwhile_is_waited_for()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        var job = await world.ClaimAsync(JobLane.Exports);
        await world.SuspendAsync();

        var after = await world.RunAsync(job!, Token);

        Assert.Equal((JobState.Queued, 0, 1), (after.State, after.Attempts, after.Postponed));
        Assert.Empty(world.Script.Exports);
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("reset")]
    [InlineData("signed out")]
    [InlineData("demoted")]
    [InlineData("gone")]
    public async Task Nothing_is_prepared_for_a_person_who_lost_their_access_after_the_order(string change)
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        await world.OrderImportAsync(world.People.HrA);
        await LoseAccessAsync(world, change);

        var export = await world.RunNextAsync(JobLane.Exports);
        var import = await world.RunNextAsync(JobLane.Imports);

        Assert.Equal((JobState.Failed, JobState.Failed), (export.State, import.State));
        Assert.Empty(world.Script.Exports);
        Assert.Empty(world.Script.Imports);
        Assert.Empty(world.StoredFiles());
        Assert.DoesNotContain(world.RunnerLog.Messages, static m => m.Contains(Alarm, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("reset")]
    [InlineData("signed out")]
    [InlineData("demoted")]
    [InlineData("gone")]
    public async Task A_file_is_thrown_away_when_the_access_was_lost_while_it_was_prepared(string change)
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = async (_, _) =>
        {
            await LoseAccessAsync(world, change);
            return JobScript.File();
        };

        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal(JobState.Failed, job.State);
        Assert.Null(job.ResultStorageKey);
        Assert.Empty(world.StoredFiles());
        Assert.Single(world.Script.Exports);
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("reset")]
    [InlineData("signed out")]
    [InlineData("demoted")]
    [InlineData("gone")]
    public async Task A_confirmed_import_saves_nothing_once_the_access_is_lost(string change)
    {
        using var world = new JobWorld(database);
        var id = await world.CheckedImportAsync(world.People.HrA);
        (await world.ConfirmAsync(world.People.HrA, id)).Ok();
        await LoseAccessAsync(world, change);

        var job = await world.RunNextAsync(JobLane.Imports);

        Assert.Equal(JobState.Failed, job.State);
        Assert.DoesNotContain(world.Script.Imports, static i => i.Applies);
        Assert.Empty(world.StoredFiles());
        Assert.DoesNotContain(world.RunnerLog.Messages, static m => m.Contains(Alarm, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_import_checked_under_a_former_password_is_refused_and_is_no_forgery()
    {
        using var world = new JobWorld(database);
        var id = await world.CheckedImportAsync(world.People.HrA);
        await LoseAccessAsync(world, "signed out");

        // The owner signed in again; whether the confirmation or the worker refuses, nobody forged anything.
        var confirmed = await world.ConfirmAsync(world.People.HrA, id);
        if (confirmed.IsSuccess)
        {
            Assert.Equal(JobState.Failed, (await world.RunNextAsync(JobLane.Imports)).State);
        }

        Assert.DoesNotContain(world.Script.Imports, static i => i.Applies);
        Assert.DoesNotContain(world.RunnerLog.Messages, static m => m.Contains(Alarm, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_disk_without_room_puts_an_export_off()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        world.People.Space.IsLow = true;

        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal((JobState.Queued, 0, 1), (job.State, job.Attempts, job.Postponed));
        Assert.Empty(world.StoredFiles());
    }

    [Fact]
    public async Task A_file_beyond_the_largest_size_fails()
    {
        using var world = new JobWorld(database, static o => o.MaxResultMegabytes = 1);
        await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = static (_, _) => Task.FromResult(JobScript.File(new string('x', (1024 * 1024) + 1)));

        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal(JobState.Failed, job.State);
        Assert.Empty(world.StoredFiles());
    }

    [Fact]
    public async Task The_service_runs_the_exports_first_and_asks_for_what_is_left()
    {
        using var world = new JobWorld(database);
        await world.OrderImportAsync(world.People.HrA);
        await world.OrderExportAsync(world.People.HrA, "first");
        await world.OrderExportAsync(world.People.HrA, "second");
        var service = world.Get<BackgroundJobService>();

        Assert.True(await service.RunNextAsync(ExportsFirst, Token));
        Assert.Equal((1, 0), (world.Script.Exports.Count, world.Script.Imports.Count));
        Assert.True(await service.RunNextAsync(ExportsFirst, Token));
        Assert.Equal((2, 0), (world.Script.Exports.Count, world.Script.Imports.Count));

        // Nothing but the import is left, so whoever looks for exports first takes it.
        Assert.True(await service.RunNextAsync(ExportsFirst, Token));
        Assert.Equal((2, 1), (world.Script.Exports.Count, world.Script.Imports.Count));
        Assert.False(await service.RunNextAsync(ExportsFirst, Token));
        Assert.Equal(3, await world.CountJobsAsync());
    }

    [Fact]
    public async Task The_service_hands_a_long_export_to_its_own_consumer()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = static (services, _) => Task.FromResult(services.GetRequiredService<ReportLimits>().IsLarge ? JobScript.File() : ReportLimits.TooLarge());
        var service = world.Get<BackgroundJobService>();
        JobLane[] large = [JobLane.LargeExports];

        Assert.True(await service.RunNextAsync(ExportsFirst, Token));
        Assert.True(await service.RunNextAsync(large, Token));

        Assert.Equal(JobState.Succeeded, (await world.JobAsync(id)).State);
    }

    [Fact]
    public async Task Exports_ordered_before_the_quota_was_full_do_not_pass_it_together()
    {
        using var world = new JobWorld(database, configure: static services => services.Configure<StorageQuotaOptions>(static o => o.JobsPersonMegabytes = 1));
        await world.OrderExportAsync(world.People.HrA, "first");
        await world.OrderExportAsync(world.People.HrA, "second");
        world.Script.Export = static (_, _) => Task.FromResult(JobScript.File(new string('x', 700 * 1024)));

        var first = await world.RunNextAsync(JobLane.Exports);
        var second = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal(JobState.Succeeded, first.State);
        Assert.Equal(JobState.Failed, second.State);
        Assert.Single(world.StoredFiles());
    }

    [Fact]
    public async Task A_consumer_out_of_memory_goes_on_or_stops_the_service()
    {
        using var world = new JobWorld(database, static o => o.Concurrency = 1);
        var id = await world.OrderExportAsync(world.People.HrA);
        var thrown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Script.Export = (_, _) =>
        {
            thrown.TrySetResult();
#pragma warning disable CA2201, MA0012 // The very exception the consumer lets through.
            throw new OutOfMemoryException();
#pragma warning restore CA2201, MA0012
        };
        var service = world.Get<BackgroundJobService>();
        await service.StartAsync(Token);
        try
        {
            await thrown.Task.WaitAsync(Limit, Token);
            world.Script.Export = static (_, _) => Task.FromResult(JobScript.File());

            // Only the lease of the attempt that ended so runs out, and the time passes only until the next one begins: a slow
            // machine would lose the lease of that one too.
            var lost = (await world.JobAsync(id)).LeaseToken;
            for (var look = 0; look < 120 && !service.ExecuteTask!.IsCompleted && await world.JobAsync(id) is { State: not JobState.Succeeded } job; look++)
            {
                if (job.LeaseToken == lost)
                {
                    await world.SqlAsync($"UPDATE background_jobs SET leased_until = clock_timestamp() - interval '1 second' WHERE lease_token = {lost}");
                    world.Time.Advance(TimeSpan.FromSeconds(11));
                    world.Get<JobSchedule>().Request(world.People.A.Id);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250), Token);
            }

            Assert.True(
                service.ExecuteTask!.IsCompleted || (await world.JobAsync(id)).State == JobState.Succeeded,
                "The consumer is gone, and the service runs on without it.");
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_job_the_database_does_not_let_take_is_not_asked_for_again_at_once()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        await world.SqlAsync($"ALTER TABLE background_jobs ADD CONSTRAINT r12_nobody_takes CHECK (state <> 'Running')");
        try
        {
            JobLane[] exports = [JobLane.Exports];
            var service = world.Get<BackgroundJobService>();

            Assert.True(await service.RunNextAsync(exports, Token));
            Assert.False(await service.RunNextAsync(exports, Token));
        }
        finally
        {
            await world.SqlAsync($"ALTER TABLE background_jobs DROP CONSTRAINT r12_nobody_takes");
        }
    }

    [Fact]
    public async Task A_query_that_takes_too_long_is_not_repeated_for_a_day()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = static (_, _) => throw new PostgresException("canceling statement due to statement timeout", "ERROR", "ERROR", PostgresErrorCodes.QueryCanceled);

        var job = await world.RunNextAsync(JobLane.Exports);
        for (var attempt = 1; attempt < BackgroundJob.MaxAttempts && job.State == JobState.Queued; attempt++)
        {
            await world.MakeDueAsync();
            job = await world.RunNextAsync(JobLane.Exports);
        }

        Assert.Equal(JobState.Failed, job.State);
    }

    [Fact]
    public async Task A_pool_without_a_free_connection_is_no_slow_query_r16_04()
    {
        await using var master = new ODC.Platform.Infrastructure.Persistence.Contexts.MasterDbContext(database.MasterOptions);
        var settings = new NpgsqlConnectionStringBuilder(Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.GetConnectionString(master.Database)) { MaxPoolSize = 1, Timeout = 1 };
        await using var source = NpgsqlDataSource.Create(settings.ConnectionString);
        await using var only = await source.OpenConnectionAsync(Token);

        var exception = await Assert.ThrowsAnyAsync<NpgsqlException>(async () => await source.OpenConnectionAsync(Token));

        Assert.False(JobFailures.TimedOut(exception));
        Assert.True(JobFailures.IsPassing(exception), $"{exception.Message} <- {exception.InnerException?.GetType().Name}");
    }

    [Fact]
    public async Task A_job_whose_turn_did_not_come_for_a_day_says_so()
    {
        // Review R16-07: no service refused it, the queue stood over the weekend.
        using var world = new JobWorld(database);
        await AgeAsync(world, await world.OrderExportAsync(world.People.HrA), TimeSpan.FromHours(25));

        var job = await world.RunNextAsync(JobLane.Exports);

        Assert.Equal((JobState.Failed, "Завдання не дочекалося своєї черги протягом доби. Замовте його ще раз."), (job.State, job.Error));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(25, true)]
    public async Task A_former_row_written_back_does_nothing_again(int hours, bool sealedAnew)
    {
        // Review R12-F07: the seals of a job that ended say the same as those of a waiting one.
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        if (sealedAnew)
        {
            await AgeAsync(world, id, TimeSpan.FromHours(hours));
        }
        else
        {
            await world.SqlAsync($"UPDATE background_jobs SET created_at = created_at + {TimeSpan.FromHours(hours)} WHERE id = {id}");
        }

        var ran = false;
        world.Script.Export = (_, _) =>
        {
            ran = true;
            return Task.FromResult(JobScript.File());
        };

        Assert.Equal(JobState.Failed, (await world.RunNextAsync(JobLane.Exports)).State);
        Assert.False(ran);
    }

    /// <summary>
    /// Takes the due export and runs it until something breaks it off.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="stopping">Cancelled when the worker stops.</param>
    /// <returns>The attempt, which is under way.</returns>
    private static async Task<Task<BackgroundJob>> BeginEndlessAsync(JobWorld world, CancellationToken stopping)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Script.Export = async (_, cancellationToken) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JobScript.File();
        };
        var job = await world.ClaimAsync(JobLane.Exports);
        var run = world.RunAsync(job!, stopping);
        await started.Task.WaitAsync(Limit, Token);
        return run;
    }

    /// <summary>
    /// Makes a job older than it is, its sealed order too.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="id">The job.</param>
    /// <param name="age">By how much.</param>
    /// <returns>The task.</returns>
    private static async Task AgeAsync(JobWorld world, Guid id, TimeSpan age)
    {
        await world.SqlAsync($"UPDATE background_jobs SET created_at = created_at - {age} WHERE id = {id}");
        var job = await world.JobAsync(id);
        var seals = world.Get<JobSeals>();
        var order = seals.OpenOrder(world.People.A.Id, job)!;
        await world.SqlAsync($"UPDATE background_jobs SET order_seal = {seals.Seal(order with { OrderedAt = job.CreatedAt })} WHERE id = {id}");
    }

    /// <summary>
    /// Makes the confirmation of an import older than it is.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="id">The job.</param>
    /// <param name="age">By how much.</param>
    /// <returns>The task.</returns>
    private static async Task AgeConfirmationAsync(JobWorld world, Guid id, TimeSpan age)
    {
        await world.SqlAsync($"UPDATE background_jobs SET confirmed_at = confirmed_at - {age} WHERE id = {id}");
        var job = await world.JobAsync(id);
        var seals = world.Get<JobSeals>();
        var confirmation = seals.OpenConfirmation(world.People.A.Id, job)!;
        await world.SqlAsync($"UPDATE background_jobs SET confirmation_seal = {seals.Seal(world.People.A.Id, confirmation with { ConfirmedAt = job.ConfirmedAt!.Value })} WHERE id = {id}");
    }

    /// <summary>
    /// Takes the access of the HR specialist away.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="change">How: "blocked", "reset" (the password), "signed out" (every session ended), "demoted" (the permission) or "gone" (from the organization).</param>
    /// <returns>The task.</returns>
    private static Task LoseAccessAsync(JobWorld world, string change) => change switch
    {
        "blocked" => world.ChangeAsync(world.People.HrA, static u => u.SetActive(false)),
        "reset" => world.ChangeAsync(world.People.HrA, static u => u.PasswordHash = null),
        "signed out" => world.ChangeAsync(world.People.HrA, static u => u.SecurityStamp = "another stamp"),
        "demoted" => world.ChangeHrAsync(Permissions.Documents.View),
        "gone" => world.EndMembershipAsync(world.People.HrA),
        _ => throw new ArgumentOutOfRangeException(nameof(change), change, "Unknown."),
    };

    /// <summary>
    /// Checks that a job was put off for a pause that costs it no attempt.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="job">The job after its attempt.</param>
    /// <param name="postponed">How often it was put off.</param>
    /// <param name="pause">The pause.</param>
    /// <returns>The task.</returns>
    private static async Task AssertWaitsAsync(JobWorld world, BackgroundJob job, int postponed, TimeSpan pause)
    {
        var now = await world.InStoreAsync(store => store.NowAsync(Token));
        Assert.Equal((JobState.Queued, 0, postponed), (job.State, job.Attempts, job.Postponed));
        Assert.InRange(job.NextAttemptAt - now, pause - TimeSpan.FromSeconds(10), pause);
    }
}
