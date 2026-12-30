using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// The queue of the background jobs in the organization's database: who takes a job, for how long, and that only whoever
/// holds the lease ends it.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class JobStoreTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Claimers_at_once_take_a_job_once()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);

        var claims = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => world.ClaimAsync(JobLane.Exports)));

        var taken = Assert.Single(claims, static c => c is not null);
        Assert.Equal(id, taken!.Id);
        Assert.Equal(JobState.Running, taken.State);
        Assert.Equal(1, taken.Attempts);
        Assert.NotNull(taken.StartedAt);
        Assert.Equal(taken.LeaseToken, (await world.JobAsync(id)).LeaseToken);
    }

    [Fact]
    public async Task An_organization_runs_one_job_of_a_lane_at_a_time()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA, "first");
        await world.OrderExportAsync(world.People.HrA, "second");
        var import = await world.OrderImportAsync(world.People.HrA);

        // Several workers see both exports at once: the index of the running ones decides.
        var claims = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => world.ClaimAsync(JobLane.Exports)));

        Assert.Single(claims, static c => c is not null);
        Assert.Null(await world.ClaimAsync(JobLane.Exports));

        // An import does not wait for an export.
        Assert.Equal(import, (await world.ClaimAsync(JobLane.Imports))?.Id);
    }

    [Fact]
    public async Task A_short_export_does_not_wait_for_a_long_one()
    {
        using var world = new JobWorld(database);
        var large = await world.OrderExportAsync(world.People.HrA, "large");
        var taken = await world.ClaimAsync(JobLane.Exports);
        Assert.True(await world.InStoreAsync(store => store.SettleAsync(large, taken!.LeaseToken!.Value, static (job, now) => job.MoveToLargeLane(now), Token)));
        var small = await world.OrderExportAsync(world.People.HrA, "small");

        Assert.Equal(large, (await world.ClaimAsync(JobLane.LargeExports))?.Id);
        Assert.Equal(small, (await world.ClaimAsync(JobLane.Exports))?.Id);
    }

    [Fact]
    public async Task The_job_due_the_longest_is_taken_first_and_one_put_off_waits()
    {
        using var world = new JobWorld(database);
        var later = await world.OrderExportAsync(world.People.HrA, "later");
        var first = await world.OrderExportAsync(world.People.HrA, "first");
        await world.SqlAsync($"UPDATE background_jobs SET next_attempt_at = clock_timestamp() + interval '1 hour' WHERE id = {later}");

        var taken = await world.ClaimAsync(JobLane.Exports);

        Assert.Equal(first, taken?.Id);
        Assert.True(await world.InStoreAsync(store => store.SettleAsync(first, taken!.LeaseToken!.Value, static (job, now) => job.Cancel(now), Token)));
        Assert.Null(await world.ClaimAsync(JobLane.Exports));
        var due = await world.InStoreAsync(store => store.FindDueAsync(JobLane.Exports, [JobWorld.Kind], Token));
        Assert.NotNull(due);
        Assert.InRange(due.Value, TimeSpan.FromMinutes(50), TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task A_kind_this_worker_does_not_know_is_left_to_another()
    {
        using var world = new JobWorld(database);
        await world.OrderExportAsync(world.People.HrA);

        Assert.Null(await world.InStoreAsync(store => store.ClaimAsync(JobLane.Exports, ["another.kind"], Token)));
        Assert.Null(await world.InStoreAsync(store => store.FindDueAsync(JobLane.Exports, ["another.kind"], Token)));
        Assert.Equal(TimeSpan.Zero, await world.InStoreAsync(store => store.FindDueAsync(JobLane.Exports, [JobWorld.Kind], Token)));
    }

    [Fact]
    public async Task A_job_of_a_dead_worker_is_taken_again_and_its_attempts_are_counted()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var taken = await world.ClaimAsync(JobLane.Exports);
            Assert.Equal(id, taken?.Id);
            Assert.Equal(attempt, taken!.Attempts);

            // Nobody takes it while its lease runs.
            Assert.Null(await world.ClaimAsync(JobLane.Exports));
            await EndLeaseAsync(world, id);
        }
    }

    [Fact]
    public async Task A_worker_that_lost_its_lease_ends_nothing()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        var lost = (await world.ClaimAsync(JobLane.Exports))!.LeaseToken!.Value;
        await EndLeaseAsync(world, id);
        var held = (await world.ClaimAsync(JobLane.Exports))!.LeaseToken!.Value;
        Assert.NotEqual(lost, held);

        Assert.Equal(JobLease.Lost, await world.InStoreAsync(store => store.RenewAsync(id, lost, Token)));
        Assert.False(await world.InStoreAsync(store => store.SettleAsync(id, lost, static (job, now) => job.Fail("late", now), Token)));
        await world.InStoreAsync(async store =>
        {
            await store.ReleaseAsync(id, lost, Token);
            return true;
        });

        var job = await world.JobAsync(id);
        Assert.Equal(JobState.Running, job.State);
        Assert.Equal(held, job.LeaseToken);
        Assert.Null(job.Error);
        Assert.Equal(JobLease.Held, await world.InStoreAsync(store => store.RenewAsync(id, held, Token)));
        Assert.True(await world.InStoreAsync(store => store.SettleAsync(id, held, static (ended, now) => ended.Fail("in time", now), Token)));
        Assert.Equal("in time", (await world.JobAsync(id)).Error);
    }

    [Fact]
    public async Task A_renewal_prolongs_the_lease_and_tells_of_a_cancellation()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        var token = (await world.ClaimAsync(JobLane.Exports))!.LeaseToken!.Value;
        await world.SqlAsync($"UPDATE background_jobs SET leased_until = clock_timestamp() + interval '10 seconds' WHERE id = {id}");

        Assert.Equal(JobLease.Held, await world.InStoreAsync(store => store.RenewAsync(id, token, Token)));
        var now = await world.InStoreAsync(store => store.NowAsync(Token));
        Assert.True((await world.JobAsync(id)).LeasedUntil > now + JobStore.Lease - TimeSpan.FromMinutes(1));

        await world.SqlAsync($"UPDATE background_jobs SET cancel_requested_at = clock_timestamp() WHERE id = {id}");
        Assert.Equal(JobLease.CancelRequested, await world.InStoreAsync(store => store.RenewAsync(id, token, Token)));
    }

    [Fact]
    public async Task A_released_job_waits_again_and_its_attempt_does_not_count()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        var token = (await world.ClaimAsync(JobLane.Exports))!.LeaseToken!.Value;

        await world.InStoreAsync(async store =>
        {
            await store.ReleaseAsync(id, token, Token);
            return true;
        });

        var job = await world.JobAsync(id);
        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal(0, job.Attempts);
        Assert.Null(job.LeaseToken);
        Assert.Equal(1, (await world.ClaimAsync(JobLane.Exports))?.Attempts);
    }

    [Fact]
    public async Task The_end_of_a_job_is_saved_over_a_change_made_meanwhile()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        var token = (await world.ClaimAsync(JobLane.Exports))!.LeaseToken!.Value;
        var saves = 0;

        var isSaved = await world.InStoreAsync(store => store.SettleAsync(
            id,
            token,
            (job, now) =>
            {
                if (saves++ == 0)
                {
                    // The lease is renewed between the reading and the save.
                    world.Sql($"UPDATE background_jobs SET leased_until = clock_timestamp() + interval '5 minutes' WHERE id = {id}");
                }

                job.Fail("over", now);
            },
            Token));

        Assert.True(isSaved);
        Assert.Equal(2, saves);
        Assert.Equal(JobState.Failed, (await world.JobAsync(id)).State);
    }

    /// <summary>
    /// Lets the lease of a job run out, as when its worker died.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="id">The job.</param>
    /// <returns>The task.</returns>
    private static Task EndLeaseAsync(JobWorld world, Guid id) => world.SqlAsync($"UPDATE background_jobs SET leased_until = clock_timestamp() - interval '1 second' WHERE id = {id}");
}
