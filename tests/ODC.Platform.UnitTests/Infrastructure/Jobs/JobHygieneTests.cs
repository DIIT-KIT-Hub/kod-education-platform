using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// What is left of the jobs goes by itself: the prepared files and the imported tables when their time is over, the rows
/// after a month, everything of a person who left, and every prepared file of an organization when somebody is erased.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class JobHygieneTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_file_whose_time_is_over_goes_and_another_stays()
    {
        using var world = new JobWorld(database);
        var over = await world.PreparedExportAsync(world.People.HrA);
        var ready = await world.PreparedExportAsync(world.People.HrA);
        var unconfirmed = await world.CheckedImportAsync(world.People.HrA);
        var waiting = await world.OrderImportAsync(world.People.HrA);
        await world.SqlAsync($"UPDATE background_jobs SET expires_at = clock_timestamp() - interval '1 second' WHERE id IN ({over}, {unconfirmed})");

        await world.TidyAsync();

        var (first, second) = (await world.JobAsync(over), await world.JobAsync(unconfirmed));
        Assert.Equal((JobState.Expired, JobState.Expired), (first.State, second.State));
        Assert.Equal((null, null, null), (first.ResultStorageKey, first.ResultSeal, first.ExpiresAt));
        Assert.Equal((null, null, null), (second.SourceStorageKey, second.Report, second.ExpiresAt));
        Assert.Equal((JobState.Succeeded, JobState.Queued), ((await world.JobAsync(ready)).State, (await world.JobAsync(waiting)).State));
        Assert.Equal(2, world.StoredFiles().Count);
        Assert.True((await world.AtDeskAsync(world.People.HrA, desk => desk.OpenFileAsync(ready, Token))).IsSuccess);
    }

    [Fact]
    public async Task The_report_of_a_saved_import_goes_and_the_import_stays_saved()
    {
        using var world = new JobWorld(database);
        var id = await world.CheckedImportAsync(world.People.HrA);
        (await world.ConfirmAsync(world.People.HrA, id)).Ok();
        await world.RunNextAsync(JobDirection.Import);
        await world.SqlAsync($"UPDATE background_jobs SET expires_at = clock_timestamp() - interval '1 second' WHERE id = {id}");

        await world.TidyAsync();

        var job = await world.JobAsync(id);
        Assert.Equal((JobState.Succeeded, (string?)null), (job.State, job.Report));
    }

    [Fact]
    public async Task A_file_a_crash_left_beside_an_ended_job_goes()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderImportAsync(world.People.HrA);
        await world.SqlAsync($"UPDATE background_jobs SET state = 'Failed', finished_at = clock_timestamp() WHERE id = {id}");

        await world.TidyAsync();

        Assert.Empty(world.StoredFiles());
        Assert.Null((await world.JobAsync(id)).SourceStorageKey);
    }

    [Fact]
    public async Task Rows_go_a_month_after_the_end_and_unfinished_ones_never()
    {
        using var world = new JobWorld(database);
        var old = await world.PreparedExportAsync(world.People.HrA);
        var recent = await world.PreparedExportAsync(world.People.HrA);
        var unfinished = await world.OrderExportAsync(world.People.HrA);
        await world.SqlAsync($"UPDATE background_jobs SET finished_at = clock_timestamp() - interval '31 days', expires_at = clock_timestamp() - interval '28 days' WHERE id = {old}");
        await world.SqlAsync($"UPDATE background_jobs SET finished_at = clock_timestamp() - interval '29 days' WHERE id = {recent}");
        await world.SqlAsync($"UPDATE background_jobs SET created_at = clock_timestamp() - interval '60 days' WHERE id = {unfinished}");

        await world.TidyAsync();

        var left = await world.ReadAsync(static db => db.Set<BackgroundJob>().Select(static j => j.Id).ToListAsync(Token));
        Assert.Equal(new[] { recent, unfinished }.Order(), left.Order());
        Assert.Single(world.StoredFiles());
    }

    [Fact]
    public async Task Erasing_a_person_ends_their_jobs_and_every_prepared_file_of_the_organization()
    {
        using var world = new JobWorld(database);

        // A list another person prepared may name whoever is erased.
        var others = await world.PreparedExportAsync(world.People.Admin);
        var othersQueued = await world.OrderExportAsync(world.People.Admin);
        var prepared = await world.CheckedImportAsync(world.People.HrA);
        var queued = await world.OrderImportAsync(world.People.HrA);

        await world.ReadAsync(async db =>
        {
            await new JobTraces().ForgetAsync(db, [world.People.HrA.Id], Token);
            return true;
        });
        await world.TidyAsync();

        Assert.Equal(JobState.Expired, (await world.JobAsync(others)).State);
        Assert.Equal((JobState.Cancelled, JobState.Cancelled), ((await world.JobAsync(prepared)).State, (await world.JobAsync(queued)).State));
        Assert.Empty(world.StoredFiles());

        // What nobody prepared yet will no longer hold them.
        Assert.Equal(JobState.Queued, (await world.JobAsync(othersQueued)).State);
        Assert.Equal(JobState.Succeeded, (await world.RunNextAsync(JobDirection.Export)).State);
    }

    [Fact]
    public async Task Nobody_erased_leaves_everything_as_it_is()
    {
        using var world = new JobWorld(database);
        var id = await world.PreparedExportAsync(world.People.HrA);

        await world.ReadAsync(async db =>
        {
            await new JobTraces().ForgetAsync(db, [], Token);
            return true;
        });

        Assert.Equal(JobState.Succeeded, (await world.JobAsync(id)).State);
    }

    [Fact]
    public async Task A_file_being_prepared_while_somebody_is_erased_is_prepared_anew()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = async (_, _) =>
        {
            await world.ReadAsync(static async db =>
            {
                await PreparedFiles.ExpireAllAsync(db, Token);
                return true;
            });
            return JobScript.File("the data of before");
        };

        var interrupted = await world.RunNextAsync(JobDirection.Export);
        Assert.Equal(JobState.Queued, interrupted.State);
        Assert.Empty(world.StoredFiles());

        world.Script.Export = static (_, _) => Task.FromResult(JobScript.File());
        Assert.Equal(JobState.Succeeded, (await world.RunNextAsync(JobDirection.Export)).State);
        var file = (await world.AtDeskAsync(world.People.HrA, desk => desk.OpenFileAsync(id, Token))).Ok();
        Assert.Equal(JobScript.FileText, await JobWorld.TextOfAsync(file.Content));
    }

    [Fact]
    public async Task Whoever_left_the_organization_leaves_no_job_behind()
    {
        using var world = new JobWorld(database);
        var prepared = await world.PreparedExportAsync(world.People.HrA);
        var queued = await world.OrderImportAsync(world.People.HrA);
        var others = await world.PreparedExportAsync(world.People.Admin);
        var person = world.People.HrA.Id;

        // Delivered late, once they have a position again, it takes nothing away.
        await LeaveAsync(world, person);
        Assert.Equal((JobState.Succeeded, JobState.Queued), ((await world.JobAsync(prepared)).State, (await world.JobAsync(queued)).State));

        await world.SqlAsync($"DELETE FROM staff_positions WHERE user_id = {person}");
        await LeaveAsync(world, person);
        await world.TidyAsync();

        Assert.Equal((JobState.Expired, JobState.Cancelled), ((await world.JobAsync(prepared)).State, (await world.JobAsync(queued)).State));
        Assert.Equal(JobState.Succeeded, (await world.JobAsync(others)).State);
        Assert.Single(world.StoredFiles());
        Assert.Null(await world.ClaimAsync(JobDirection.Import));
    }

    [Fact]
    public async Task A_running_job_of_whoever_left_leaves_no_file()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);
        world.Script.Export = async (_, _) =>
        {
            await world.SqlAsync($"DELETE FROM staff_positions WHERE user_id = {world.People.HrA.Id}");
            await LeaveAsync(world, world.People.HrA.Id);
            return JobScript.File();
        };

        var job = await world.RunNextAsync(JobDirection.Export);

        Assert.Equal((JobState.Cancelled, (string?)null), (job.State, job.ResultStorageKey));
        Assert.Empty(world.StoredFiles());
    }

    [Fact]
    public async Task The_sweep_of_the_storage_knows_the_files_a_job_names()
    {
        using var world = new JobWorld(database);
        var result = (await world.JobAsync(await world.PreparedExportAsync(world.People.HrA))).ResultStorageKey!;
        var source = (await world.JobAsync(await world.OrderImportAsync(world.People.HrA))).SourceStorageKey!;
        var references = new JobFileReferences();

        var named = await world.ReadAsync(db => references.FindAsync(db, [result, source, "jobs/2026/12/nobody"], Token));

        Assert.Equal([JobFileReferences.StorageCategory], references.Categories);
        Assert.Equal(new[] { result, source }.Order(StringComparer.Ordinal), named.Order(StringComparer.Ordinal));
        Assert.True(JobFileReferences.IsOwn(result));
        Assert.False(JobFileReferences.IsOwn("documents/2026/12/one"));
        Assert.False(JobFileReferences.IsOwn(null));
    }

    /// <summary>
    /// Delivers the event that a person left the organization.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="person">The person.</param>
    /// <returns>Always true.</returns>
    private static Task<bool> LeaveAsync(JobWorld world, Guid person) => world.ReadAsync(async db =>
    {
        await new JobOffboarding(db).HandleAsync(new LeftOrganization(person), Token);
        return true;
    });
}
