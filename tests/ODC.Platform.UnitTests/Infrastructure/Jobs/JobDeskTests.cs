using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// What a person does with their exports and imports: orders within the limits, a repeated request, nobody else's jobs, a
/// download that asks for the rights again, the confirmation and the cancellation, and the checks of an imported file.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class JobDeskTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The code of what a person may not see.
    /// </summary>
    private const string NotFound = "not_found";

    /// <summary>
    /// The beginning of the desk's line about a forged row.
    /// </summary>
    private const string Alarm = "does not match its row";

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_has_so_many_unfinished_jobs_at_most()
    {
        using var world = new JobWorld(database, static o => o.UnfinishedPerPerson = 3);
        var first = await world.OrderExportAsync(world.People.HrA);
        await world.CheckedImportAsync(world.People.HrA);
        await world.OrderImportAsync(world.People.HrA);

        Assert.Equal(JobOrders.LimitCode, (await world.TryOrderExportAsync(world.People.HrA)).Error?.Code);
        Assert.Equal(JobOrders.LimitCode, (await world.TryOrderImportAsync(world.People.HrA)).Error?.Code);
        Assert.Equal(3, await world.CountJobsAsync());
        Assert.Equal(2, world.StoredFiles().Count);

        // The limit is each person's own, and an ended job gives its place back.
        Assert.True((await world.TryOrderExportAsync(world.People.Admin)).IsSuccess);
        Assert.True((await world.AtDeskAsync(world.People.HrA, desk => desk.RemoveAsync(first, Token))).IsSuccess);
        Assert.True((await world.TryOrderExportAsync(world.People.HrA)).IsSuccess);
    }

    [Fact]
    public async Task An_organization_has_so_many_unfinished_jobs_at_most()
    {
        using var world = new JobWorld(database, static o => o.UnfinishedPerOrganization = 2);
        await world.OrderExportAsync(world.People.HrA);
        await world.OrderExportAsync(world.People.Admin);

        Assert.Equal(JobOrders.LimitCode, (await world.TryOrderExportAsync(world.People.Shared)).Error?.Code);

        await world.RunNextAsync(JobLane.Exports);
        Assert.True((await world.TryOrderExportAsync(world.People.Shared)).IsSuccess);
    }

    [Fact]
    public async Task Orders_at_once_do_not_pass_the_limit_together()
    {
        using var world = new JobWorld(database, static o => o.UnfinishedPerPerson = 3);

        var orders = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => world.TryOrderExportAsync(world.People.HrA)));

        Assert.Equal(3, orders.Count(static o => o.IsSuccess));
        Assert.Equal(3, await world.CountJobsAsync());
    }

    [Fact]
    public async Task A_repeated_request_gives_the_same_job()
    {
        using var world = new JobWorld(database);
        var key = Guid.NewGuid();
        var importKey = Guid.NewGuid();

        var orders = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => world.TryOrderExportAsync(world.People.HrA, requestKey: key)));
        var first = (await world.TryOrderImportAsync(world.People.HrA, requestKey: importKey)).Ok();
        var again = (await world.TryOrderImportAsync(world.People.HrA, requestKey: importKey)).Ok();

        Assert.Single(orders.Select(static o => o.Ok().Id).Distinct());
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(2, await world.CountJobsAsync());
        Assert.Single(world.StoredFiles());

        // The key is its owner's: another person's request with it is a request of its own.
        Assert.NotEqual(orders[0].Ok().Id, (await world.TryOrderExportAsync(world.People.Admin, requestKey: key)).Ok().Id);
    }

    [Fact]
    public async Task Imports_repeated_at_once_keep_one_job_and_one_file()
    {
        using var world = new JobWorld(database);
        var key = Guid.NewGuid();

        var orders = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => world.TryOrderImportAsync(world.People.HrA, requestKey: key)));

        Assert.Single(orders.Select(static o => o.Ok().Id).Distinct());
        Assert.Equal(1, await world.CountJobsAsync());
        Assert.Single(world.StoredFiles());
    }

    [Fact]
    public async Task A_key_used_for_another_kind_is_refused()
    {
        using var world = new JobWorld(database);
        var key = Guid.NewGuid();
        (await world.TryOrderImportAsync(world.People.HrA, JobWorld.GuardedKind, key)).Ok();

        Assert.Equal(JobOrders.RequestKeyCode, (await world.TryOrderImportAsync(world.People.HrA, JobWorld.Kind, key)).Error?.Code);
        Assert.Equal(1, await world.CountJobsAsync());
        Assert.Single(world.StoredFiles());
    }

    [Fact]
    public async Task A_key_used_for_an_export_does_not_answer_an_import_of_the_same_name()
    {
        using var world = new JobWorld(database);
        var key = Guid.NewGuid();
        (await world.TryOrderExportAsync(world.People.HrA, requestKey: key)).Ok();

        Assert.Equal(JobOrders.RequestKeyCode, (await world.TryOrderImportAsync(world.People.HrA, JobWorld.Kind, key)).Error?.Code);
    }

    [Fact]
    public async Task What_ended_is_new_until_its_owner_saw_it()
    {
        using var world = new JobWorld(database);
        var (hr, admin) = (world.People.HrA, world.People.Admin);
        var ready = await world.PreparedExportAsync(hr);
        var import = await world.CheckedImportAsync(hr);
        var waiting = await world.OrderExportAsync(hr);

        Assert.Equal((1, 1), await UnseenAsync(hr));
        Assert.Equal((0, 0), await UnseenAsync(admin));
        var listed = (await world.AtDeskAsync(hr, desk => desk.ListAsync(null, new PageRequest(), Token))).Items.ToDictionary(static j => j.Id, static j => j.IsNew);
        Assert.Equal((true, true, false), (listed[ready], listed[import], listed[waiting]));

        // Nobody marks another person's job, and one that still waits is not seen ahead of its end.
        await SeeAsync(admin, ready);
        await SeeAsync(hr, ready, waiting);
        Assert.Equal((0, 1), await UnseenAsync(hr));
        await world.RunNextAsync(JobLane.Exports);
        Assert.Equal((1, 1), await UnseenAsync(hr));

        // A confirmed import ends once more, and that is news again.
        await SeeAsync(hr, import, waiting);
        Assert.Equal((0, 0), await UnseenAsync(hr));
        (await world.ConfirmAsync(hr, import)).Ok();
        Assert.Equal((0, 0), await UnseenAsync(hr));
        await world.RunNextAsync(JobLane.Imports);
        Assert.Equal((0, 1), await UnseenAsync(hr));

        Task<(int Exports, int Imports)> UnseenAsync(User user) => world.AtDeskAsync(
            user,
            async desk => (await desk.CountUnseenAsync(JobDirection.Export, Token), await desk.CountUnseenAsync(JobDirection.Import, Token)));

        Task<bool> SeeAsync(User user, params Guid[] ids) => world.AtDeskAsync(user, async desk =>
        {
            await desk.MarkSeenAsync(ids, Token);
            return true;
        });
    }

    [Fact]
    public async Task Prepared_files_that_fill_the_quota_stop_new_exports()
    {
        using var world = new JobWorld(database, configure: static services => services.Configure<StorageQuotaOptions>(static o => o.JobsPersonMegabytes = 1));
        var id = await world.PreparedExportAsync(world.People.HrA);
        await world.SqlAsync($"UPDATE background_jobs SET result_size = 1048576 WHERE id = {id}");

        Assert.Equal("storage_quota", (await world.TryOrderExportAsync(world.People.HrA)).Error?.Code);

        // Another person still orders, and a removed file gives its room back.
        Assert.True((await world.TryOrderExportAsync(world.People.Shared)).IsSuccess);
        Assert.True((await world.AtDeskAsync(world.People.HrA, desk => desk.RemoveAsync(id, Token))).IsSuccess);
        Assert.True((await world.TryOrderExportAsync(world.People.HrA)).IsSuccess);
    }

    [Fact]
    public async Task A_person_sees_their_own_jobs_newest_first()
    {
        using var world = new JobWorld(database);
        var export = await world.OrderExportAsync(world.People.HrA);
        var import = await world.OrderImportAsync(world.People.HrA);
        await world.OrderExportAsync(world.People.Admin);

        var all = await world.AtDeskAsync(world.People.HrA, desk => desk.ListAsync(null, new PageRequest(), Token));
        var imports = await world.AtDeskAsync(world.People.HrA, desk => desk.ListAsync(JobDirection.Import, new PageRequest(), Token));

        Assert.Equal([import, export], all.Items.Select(static j => j.Id));
        Assert.Equal(2, all.TotalCount);
        var shown = Assert.Single(imports.Items);
        Assert.Equal((import, "people.csv", true, false, false), (shown.Id, shown.FileName, shown.CanCancel, shown.CanConfirm, shown.CanDownload));
    }

    [Fact]
    public async Task Nobody_finds_the_job_of_another_person_not_even_an_administrator()
    {
        using var world = new JobWorld(database);
        var export = await world.PreparedExportAsync(world.People.HrA);
        var import = await world.CheckedImportAsync(world.People.HrA);
        var administrator = world.People.Admin;

        Assert.Empty((await world.AtDeskAsync(administrator, desk => desk.ListAsync(null, new PageRequest(), Token))).Items);
        Assert.Equal(NotFound, (await world.AtDeskAsync(administrator, desk => desk.FindAsync(export, Token))).Error?.Code);
        Assert.Equal(NotFound, (await world.AtDeskAsync(administrator, desk => desk.OpenFileAsync(export, Token))).Error?.Code);
        Assert.Equal(NotFound, (await world.AtDeskAsync(administrator, desk => desk.RemoveAsync(export, Token))).Error?.Code);
        Assert.Equal(NotFound, (await world.ConfirmAsync(administrator, import)).Error?.Code);
        Assert.Equal((JobState.Succeeded, JobState.AwaitingConfirmation), ((await world.JobAsync(export)).State, (await world.JobAsync(import)).State));
    }

    [Fact]
    public async Task A_prepared_file_is_given_to_its_owner_and_every_download_is_audited()
    {
        using var world = new JobWorld(database);
        var id = await world.PreparedExportAsync(world.People.HrA);
        Assert.True((await world.AtDeskAsync(world.People.HrA, desk => desk.FindAsync(id, Token))).Ok().CanDownload);

        for (var time = 0; time < 2; time++)
        {
            var file = (await world.AtDeskAsync(world.People.HrA, desk => desk.OpenFileAsync(id, Token))).Ok();
            Assert.Equal("people.xlsx", file.FileName);
            Assert.Equal(JobScript.FileText, await JobWorld.TextOfAsync(file.Content));
        }

        var entries = await world.AuditAsync(AuditActions.JobFileDownloaded);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry => Assert.Equal(((Guid?)world.People.HrA.Id, id.ToString()), (entry.UserId, entry.EntityId)));
    }

    [Fact]
    public async Task A_file_is_not_given_to_whoever_lost_the_permission()
    {
        using var world = new JobWorld(database);
        var id = await world.PreparedExportAsync(world.People.HrA);
        await world.ChangeHrAsync(Permissions.Documents.View);

        var refused = await world.AtDeskAsync(world.People.HrA, desk => desk.OpenFileAsync(id, Token));

        Assert.Equal(ErrorType.Forbidden, refused.Error?.Type);
        Assert.Empty(await world.AuditAsync(AuditActions.JobFileDownloaded));
    }

    [Theory]
    [InlineData("permissions")]
    [InlineData("unit")]
    [InlineData("password")]
    public async Task A_file_prepared_with_other_rights_is_not_given(string change)
    {
        using var world = new JobWorld(database);
        var id = await world.PreparedExportAsync(world.People.HrA);
        switch (change)
        {
            case "permissions":
                await world.ChangeHrAsync(Permissions.Users.Export, Permissions.Users.View);
                break;
            case "unit":
                var member = await world.People.Db.Members.SingleAsync(m => m.Id == world.People.HrA.Id, Token);
                member.SetPositions([(world.People.SDev.Id, world.People.Hr.Id, null, true)]);
                await world.People.Db.SaveChangesAsync(Token);
                break;
            default:
                await world.ChangeAsync(world.People.HrA, static u => u.SecurityStamp = "another stamp");
                break;
        }

        var refused = await world.AtDeskAsync(world.People.HrA, desk => desk.OpenFileAsync(id, Token));

        Assert.Equal(JobDesk.RightsChangedCode, refused.Error?.Code);
    }

    [Fact]
    public async Task A_file_that_is_not_ready_or_not_there_any_more_is_unavailable()
    {
        using var world = new JobWorld(database);
        var id = await world.OrderExportAsync(world.People.HrA);
        Assert.Equal(JobDesk.FileUnavailableCode, (await world.AtDeskAsync(world.People.HrA, desk => desk.OpenFileAsync(id, Token))).Error?.Code);

        await world.RunNextAsync(JobLane.Exports);
        await world.SqlAsync($"UPDATE background_jobs SET expires_at = clock_timestamp() - interval '1 second' WHERE id = {id}");

        Assert.False((await world.AtDeskAsync(world.People.HrA, desk => desk.FindAsync(id, Token))).Ok().CanDownload);
        Assert.Equal(JobDesk.FileUnavailableCode, (await world.AtDeskAsync(world.People.HrA, desk => desk.OpenFileAsync(id, Token))).Error?.Code);
    }

    [Fact]
    public async Task A_file_of_a_kind_that_is_gone_is_outdated()
    {
        using var world = new JobWorld(database);
        var id = await world.PreparedExportAsync(world.People.HrA);
        await world.SqlAsync($"UPDATE background_jobs SET kind = 'old.kind' WHERE id = {id}");

        Assert.Equal(JobDesk.OutdatedCode, (await world.AtDeskAsync(world.People.HrA, desk => desk.OpenFileAsync(id, Token))).Error?.Code);
    }

    [Fact]
    public async Task A_file_handed_to_another_person_in_the_database_is_not_given()
    {
        using var world = new JobWorld(database);
        var taken = await world.PreparedExportAsync(world.People.HrA);
        var mine = await world.PreparedExportAsync(world.People.Admin);
        await world.SqlAsync($"UPDATE background_jobs SET requested_by_id = {world.People.Admin.Id} WHERE id = {taken}");

        Assert.Equal(JobDesk.FileUnavailableCode, (await world.AtDeskAsync(world.People.Admin, desk => desk.OpenFileAsync(taken, Token))).Error?.Code);

        // Nor through one's own job that names the other file.
        await world.SqlAsync($"UPDATE background_jobs AS j SET result_storage_key = o.result_storage_key FROM background_jobs AS o WHERE j.id = {mine} AND o.id = {taken}");
        Assert.Equal(JobDesk.FileUnavailableCode, (await world.AtDeskAsync(world.People.Admin, desk => desk.OpenFileAsync(mine, Token))).Error?.Code);

        Assert.Equal(2, world.DeskLog.Messages.Count(static m => m.Contains(Alarm, StringComparison.Ordinal)));
        Assert.Empty(await world.AuditAsync(AuditActions.JobFileDownloaded));
    }

    [Fact]
    public async Task An_import_that_asks_for_it_needs_a_fresh_confirmation_twice()
    {
        using var world = new JobWorld(database);
        world.StepUp.Confirmed = false;
        Assert.Equal(RequiresStepUpAttribute.ErrorCode, (await world.TryOrderImportAsync(world.People.HrA, JobWorld.GuardedKind)).Error?.Code);
        Assert.Equal(0, await world.CountJobsAsync());
        Assert.Empty(world.StoredFiles());
        Assert.Empty(world.Scanner.Scanned);

        // One that does not ask is taken.
        Assert.True((await world.TryOrderImportAsync(world.People.HrA)).IsSuccess);
        await world.RunNextAsync(JobLane.Imports);

        world.StepUp.Confirmed = true;
        var id = await world.CheckedImportAsync(world.People.HrA, JobWorld.GuardedKind);
        world.StepUp.Confirmed = false;
        Assert.Equal(RequiresStepUpAttribute.ErrorCode, (await world.ConfirmAsync(world.People.HrA, id)).Error?.Code);
        Assert.Equal(JobState.AwaitingConfirmation, (await world.JobAsync(id)).State);

        world.StepUp.Confirmed = true;
        Assert.True((await world.ConfirmAsync(world.People.HrA, id)).IsSuccess);
        Assert.Equal(JobState.Succeeded, (await world.RunNextAsync(JobLane.Imports)).State);
    }

    [Fact]
    public async Task An_import_needs_its_permission_at_the_order_and_at_the_confirmation()
    {
        using var world = new JobWorld(database);

        Assert.Equal(ErrorType.Forbidden, (await world.TryOrderImportAsync(world.People.EmployeeA)).Error?.Type);
        Assert.Equal(NotFound, (await world.TryOrderImportAsync(world.People.HrA, "no.such.kind")).Error?.Code);
        Assert.Empty(world.StoredFiles());

        var id = await world.CheckedImportAsync(world.People.HrA);
        await world.ChangeHrAsync(Permissions.Users.View);
        Assert.Equal(ErrorType.Forbidden, (await world.ConfirmAsync(world.People.HrA, id)).Error?.Type);
        Assert.Equal(JobState.AwaitingConfirmation, (await world.JobAsync(id)).State);
    }

    [Theory]
    [InlineData(ScanOutcome.Infected, UploadScan.InfectedCode)]
    [InlineData(ScanOutcome.Unavailable, UploadScan.UnavailableCode)]
    public async Task A_file_the_scan_refuses_is_not_stored(ScanOutcome outcome, string code)
    {
        using var world = new JobWorld(database);
        world.Scanner.Answer = new ScanResult(outcome, "Eicar-Test-Signature");

        var refused = await world.TryOrderImportAsync(world.People.HrA);

        Assert.Equal(code, refused.Error?.Code);
        Assert.Equal("import", Assert.Single(world.Scanner.Scanned).Kind);
        Assert.Equal(0, await world.CountJobsAsync());
        Assert.Empty(world.StoredFiles());
        Assert.Equal(outcome == ScanOutcome.Infected ? 1 : 0, (await world.AuditAsync(AuditActions.MalwareRefused)).Count);

        // The room it would have taken is free again.
        Assert.Equal(0, await world.ReadAsync(static db => db.Set<StorageReservation>().CountAsync(Token)));
    }

    [Theory]
    [InlineData("people.xlsx", JobWorld.Sheet)]
    [InlineData("people", JobWorld.Sheet)]
    [InlineData("people.csv", "")]
    public async Task A_file_the_import_does_not_take_is_refused(string name, string content)
    {
        using var world = new JobWorld(database);

        var refused = await world.TryOrderImportAsync(world.People.HrA, fileName: name, content: content);

        Assert.Equal(ErrorType.Validation, refused.Error?.Type);
        Assert.Empty(world.StoredFiles());
        Assert.Empty(world.Scanner.Scanned);
    }

    [Fact]
    public async Task A_file_beyond_the_size_or_the_quota_is_refused()
    {
        using var world = new JobWorld(database, configure: static services => services.Configure<StorageQuotaOptions>(static o => o.JobsPersonMegabytes = 1));

        Assert.Equal(ErrorType.Validation, (await world.TryOrderImportAsync(world.People.HrA, content: new string('x', (1024 * 1024) + 1))).Error?.Type);

        // Two files that fit alone do not fit together.
        var half = new string('x', 700 * 1024);
        Assert.True((await world.TryOrderImportAsync(world.People.HrA, content: half)).IsSuccess);
        Assert.Equal(StorageQuota.ErrorCode, (await world.TryOrderImportAsync(world.People.HrA, content: half)).Error?.Code);
        Assert.Single(world.StoredFiles());
    }

    [Fact]
    public async Task An_import_is_confirmed_once()
    {
        using var world = new JobWorld(database);
        var queued = await world.OrderImportAsync(world.People.HrA);
        Assert.Equal(JobDesk.NotConfirmableCode, (await world.ConfirmAsync(world.People.HrA, queued)).Error?.Code);
        await world.RunNextAsync(JobLane.Imports);

        Assert.True((await world.ConfirmAsync(world.People.HrA, queued)).IsSuccess);
        Assert.Equal(JobDesk.NotConfirmableCode, (await world.ConfirmAsync(world.People.HrA, queued)).Error?.Code);
        Assert.Single(await world.AuditAsync(AuditActions.JobImportConfirmed));

        // What is being saved is not cancelled any more.
        Assert.Equal(JobDesk.ApplyingCode, (await world.AtDeskAsync(world.People.HrA, desk => desk.RemoveAsync(queued, Token))).Error?.Code);
    }

    [Fact]
    public async Task An_import_whose_time_is_over_or_whose_row_was_changed_is_not_confirmed()
    {
        using var world = new JobWorld(database);
        var late = await world.CheckedImportAsync(world.People.HrA);
        await world.SqlAsync($"UPDATE background_jobs SET expires_at = clock_timestamp() - interval '1 second' WHERE id = {late}");
        var forged = await world.CheckedImportAsync(world.People.HrA);
        await world.SqlAsync($"UPDATE background_jobs SET order_seal = 'somebody wrote it' WHERE id = {forged}");

        Assert.Equal(JobDesk.NotConfirmableCode, (await world.ConfirmAsync(world.People.HrA, late)).Error?.Code);
        Assert.DoesNotContain(world.DeskLog.Messages, static m => m.Contains(Alarm, StringComparison.Ordinal));
        Assert.Equal(JobDesk.NotConfirmableCode, (await world.ConfirmAsync(world.People.HrA, forged)).Error?.Code);
        Assert.Contains(world.DeskLog.Messages, static m => m.Contains(Alarm, StringComparison.Ordinal));
    }

    [Fact]
    public async Task What_the_owner_gives_up_goes_with_its_files()
    {
        using var world = new JobWorld(database);
        var ready = await world.PreparedExportAsync(world.People.HrA);
        var checkedImport = await world.CheckedImportAsync(world.People.HrA);
        var queued = await world.OrderImportAsync(world.People.HrA);
        Assert.Equal(3, world.StoredFiles().Count);

        foreach (var id in new[] { ready, checkedImport, queued, queued })
        {
            Assert.True((await world.AtDeskAsync(world.People.HrA, desk => desk.RemoveAsync(id, Token))).IsSuccess);
        }

        Assert.Equal(JobState.Expired, (await world.JobAsync(ready)).State);
        Assert.Equal((JobState.Cancelled, (string?)null), ((await world.JobAsync(checkedImport)).State, (await world.JobAsync(checkedImport)).Report));
        Assert.Equal(JobState.Cancelled, (await world.JobAsync(queued)).State);
        Assert.Empty(world.StoredFiles());

        // Giving up what is over already changes nothing.
        Assert.Equal(3, (await world.AuditAsync(AuditActions.JobCancelled)).Count);
        Assert.Null(await world.ClaimAsync(JobLane.Imports));
    }

    [Fact]
    public async Task Whoever_is_no_member_orders_nothing()
    {
        using var world = new JobWorld(database);

        // The server itself has no person to order for.
        var refused = await world.AsServerAsync(services => services.GetRequiredService<JobOrders>()
            .AddAsync(world.Get<JobKinds>().FindReport(typeof(JobSheetQuery))!, "{}", "xlsx", null, steppedUp: false, null, Token));

        Assert.Equal(ErrorType.Forbidden, refused.Error?.Type);
        Assert.Equal(0, await world.CountJobsAsync());
        Assert.Empty(await world.ReadAsync(ReadActionsAsync));
    }

    [Fact]
    public async Task The_same_order_while_the_first_one_waits_is_the_first_one()
    {
        // Review R12-F08: a second click, or a request sent again with another key, prepared the file twice.
        using var world = new JobWorld(database);
        var first = await world.OrderExportAsync(world.People.HrA, "Коваль");

        Assert.Equal(first, await world.OrderExportAsync(world.People.HrA, "Коваль"));
        Assert.NotEqual(first, await world.OrderExportAsync(world.People.HrA, "Мельник"));
        Assert.NotEqual(first, await world.OrderExportAsync(world.People.Admin, "Коваль"));
        while (await world.ReadAsync(static db => db.Set<BackgroundJob>().AnyAsync(static j => j.State == JobState.Queued, Token)))
        {
            await world.RunNextAsync(JobLane.Exports);
        }

        // Once it is made the data may be others.
        Assert.NotEqual(first, await world.OrderExportAsync(world.People.HrA, "Коваль"));
    }

    [Fact]
    public async Task A_key_used_for_another_request_is_refused()
    {
        // Review R12-F08: the person got the file of the former filter for the new one.
        using var world = new JobWorld(database);
        var key = Guid.NewGuid();
        var importKey = Guid.NewGuid();
        Assert.True((await world.TryOrderExportAsync(world.People.HrA, "Коваль", key)).IsSuccess);
        Assert.True((await world.TryOrderImportAsync(world.People.HrA, requestKey: importKey)).IsSuccess);

        Assert.Equal(JobOrders.RequestKeyCode, (await world.TryOrderExportAsync(world.People.HrA, "Мельник", key)).Error?.Code);
        Assert.Equal(JobOrders.RequestKeyCode, (await world.TryOrderImportAsync(world.People.HrA, requestKey: importKey, content: "email\nother@example.com\n")).Error?.Code);
        Assert.Equal(2, await world.CountJobsAsync());
        Assert.Single(world.StoredFiles());
    }

    /// <summary>
    /// Reads the audit entries of the exchange.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <returns>The actions.</returns>
    private static Task<List<string>> ReadActionsAsync(OrganizationDbContext db)
        => db.AuditEntries.Where(static e => e.Action.StartsWith("exchange.")).Select(static e => e.Action).ToListAsync(Token);
}
