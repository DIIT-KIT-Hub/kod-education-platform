using System.Runtime.CompilerServices;
using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// The row of a job is no authority: whoever writes or changes one in the database has nothing done by the worker and gets
/// no more than a failed job, since the order, the confirmation and the file are sealed by the cabinet.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class JobSealTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The beginning of the line the operator is told by.
    /// </summary>
    private const string Alarm = "does not match its sealed order";

    [Theory]
    [InlineData("requested_by_id = (SELECT id FROM members WHERE email = 'employee.a@example.com')")]
    [InlineData("direction = 'Import'")]
    [InlineData("format = 'pdf'")]
    [InlineData("parameters_version = 2")]
    [InlineData("parameters = 'somebody wrote it'")]
    [InlineData("parameters = ''")]
    [InlineData("order_seal = 'somebody wrote it'")]
    [InlineData("order_seal = ''")]
    public async Task An_export_changed_in_the_database_runs_nothing(string change)
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        await ChangeAsync(world, id, change);

        var job = await world.RunNextAsync((await world.JobAsync(id)).Direction);

        AssertRefused(world, job);
        Assert.Empty(world.StoredFiles());
    }

    [Theory]
    [InlineData("kind = 'tests.guarded'")]
    [InlineData("requested_by_id = (SELECT id FROM members WHERE email = 'shared@example.com')")]
    [InlineData("source_sha256 = repeat('0', 64)")]
    [InlineData("state = 'Queued', confirmed_at = clock_timestamp()")]
    [InlineData("state = 'Queued', confirmed_at = clock_timestamp(), confirmation_seal = order_seal")]
    public async Task An_import_changed_in_the_database_runs_nothing(string change)
    {
        using var world = new JobWorld(database);
        var id = await world.OrderImportAsync(world.People.HrA);
        await ChangeAsync(world, id, change);

        AssertRefused(world, await world.RunNextAsync(JobDirection.Import));
    }

    [Fact]
    public async Task The_parameters_and_the_seal_of_another_job_do_not_fit()
    {
        using var world = new JobWorld(database);
        var other = await world.OrderExportAsync(world.People.HrA, "other");
        var id = await world.OrderExportAsync(world.People.HrA, "mine");
        await world.SqlAsync($"UPDATE background_jobs AS j SET parameters = o.parameters, order_seal = o.order_seal FROM background_jobs AS o WHERE j.id = {id} AND o.id = {other}");
        await world.SqlAsync($"UPDATE background_jobs SET next_attempt_at = clock_timestamp() + interval '1 hour' WHERE id = {other}");

        AssertRefused(world, await world.RunNextAsync(JobDirection.Export));

        // The other one, which nobody touched, is prepared as ordered.
        await world.MakeDueAsync();
        Assert.Equal(JobState.Succeeded, (await world.RunNextAsync(JobDirection.Export)).State);
        Assert.Equal(["other"], world.Script.Exports);
    }

    [Fact]
    public async Task A_row_somebody_inserted_runs_nothing()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        var forged = Guid.NewGuid();
        await world.SqlAsync($"INSERT INTO background_jobs SELECT (jsonb_populate_record(b, jsonb_build_object('id', {forged}))).* FROM background_jobs AS b WHERE b.id = {id}");
        await world.SqlAsync($"UPDATE background_jobs SET next_attempt_at = clock_timestamp() + interval '1 hour' WHERE id = {id}");

        var job = await world.RunNextAsync(JobDirection.Export);

        Assert.Equal(forged, job.Id);
        AssertRefused(world, job);
    }

    [Fact]
    public async Task A_source_replaced_by_the_file_of_another_job_is_not_read()
    {
        using var world = new JobWorld(database);
        var other = (await world.TryOrderImportAsync(world.People.HrA, content: "email;name\nmallory@example.com;Mallory\n")).Ok().Id;
        var id = await world.OrderImportAsync(world.People.HrA);
        await world.SqlAsync($"UPDATE background_jobs AS j SET source_storage_key = o.source_storage_key FROM background_jobs AS o WHERE j.id = {id} AND o.id = {other}");
        await world.SqlAsync($"UPDATE background_jobs SET next_attempt_at = clock_timestamp() + interval '1 hour' WHERE id = {other}");

        AssertRefused(world, await world.RunNextAsync(JobDirection.Import));
    }

    [Fact]
    public async Task A_source_of_another_category_is_neither_read_nor_deleted()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderImportAsync(world.People.HrA);
        await ChangeAsync(world, id, "source_storage_key = 'documents/2026/12/0123456789abcdef0123456789abcdef'");

        AssertRefused(world, await world.RunNextAsync(JobDirection.Import));

        // Only the file of the job itself was there, and the worker deletes nothing by a name it did not give.
        Assert.Single(world.StoredFiles());
    }

    [Theory]
    [InlineData("confirmation_seal = 'somebody wrote it'")]
    [InlineData("report = 'somebody wrote it'")]
    [InlineData("report = NULL")]
    [InlineData("source_sha256 = repeat('0', 64)")]
    public async Task A_confirmed_import_changed_in_the_database_saves_nothing(string change)
    {
        using var world = new JobWorld(database);
        var id = await world.CheckedImportAsync(world.People.HrA);
        (await world.ConfirmAsync(world.People.HrA, id)).Ok();
        world.Script.Imports.Clear();
        await ChangeAsync(world, id, change);

        AssertRefused(world, await world.RunNextAsync(JobDirection.Import));
    }

    [Fact]
    public async Task The_confirmation_of_another_import_does_not_fit()
    {
        using var world = new JobWorld(database);
        var other = await world.CheckedImportAsync(world.People.HrA);
        (await world.ConfirmAsync(world.People.HrA, other)).Ok();
        await world.SqlAsync($"UPDATE background_jobs SET next_attempt_at = clock_timestamp() + interval '1 hour' WHERE id = {other}");
        var id = await world.CheckedImportAsync(world.People.HrA);
        world.Script.Imports.Clear();
        await world.SqlAsync($"""
            UPDATE background_jobs AS j
            SET state = 'Queued', confirmed_at = o.confirmed_at, confirmation_seal = o.confirmation_seal, report = o.report, next_attempt_at = clock_timestamp()
            FROM background_jobs AS o
            WHERE j.id = {id} AND o.id = {other}
            """);

        AssertRefused(world, await world.RunNextAsync(JobDirection.Import));
    }

    [Fact]
    public async Task The_parameters_of_a_job_are_not_readable_in_the_database()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA, "a searched name");

        var job = await world.JobAsync(id);

        Assert.NotEmpty(job.Parameters);
        Assert.DoesNotContain("searched", job.Parameters, StringComparison.Ordinal);
        Assert.Null(world.Get<JobSeals>().OpenOrder(world.People.B.Id, job));
        Assert.Equal(world.People.HrA.Id, world.Get<JobSeals>().OpenOrder(world.People.A.Id, job)?.UserId);
    }

    /// <summary>
    /// Checks that nothing was done for a job, that it failed and that the operator is told.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="job">The job after its attempt.</param>
    private static void AssertRefused(JobWorld world, BackgroundJob job)
    {
        Assert.Equal(JobState.Failed, job.State);
        Assert.NotNull(job.Error);
        Assert.Null(job.LeaseToken);
        Assert.Empty(world.Script.Exports);
        Assert.Empty(world.Script.Imports);
        Assert.Contains(world.RunnerLog.Messages, static m => m.Contains(Alarm, StringComparison.Ordinal));
    }

    /// <summary>
    /// Changes a row past the application.
    /// </summary>
    /// <param name="world">The cabinet.</param>
    /// <param name="id">The job.</param>
    /// <param name="change">What is set.</param>
    /// <returns>The task.</returns>
    private static Task ChangeAsync(JobWorld world, Guid id, string change)
        => world.SqlAsync(FormattableStringFactory.Create("UPDATE background_jobs SET " + change + " WHERE id = {0}", id));
}
