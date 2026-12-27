using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Organizations.Backups.Commands.RequestBackup;
using ODC.Modules.Organizations.Backups.Queries.GetBackupStatus;
using ODC.Modules.Organizations.Backups.Queries.ListBackups;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.UnitTests.Backups;

/// <summary>
/// The backups as a platform administrator sees and asks for them.
/// </summary>
public sealed class BackupSliceTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with two organizations.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The test databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The signals of the requests.
    /// </summary>
    private readonly BackupQueue _queue = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="BackupSliceTests"/> class on emptied databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public BackupSliceTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _world.Dispose();
        _queue.Dispose();
    }

    [Fact]
    public async Task A_request_is_queued_once_audited_and_wakes_the_background_work()
    {
        var token = TestContext.Current.CancellationToken;
        var audit = new RecordingAudit();
        var admin = As(_world.Admin, audit);

        Assert.True((await admin.SendAsync(new RequestBackupCommand(_world.B.Id))).IsSuccess);
        Assert.True((await admin.SendAsync(new RequestBackupCommand(null))).IsSuccess);
        var again = await admin.SendAsync(new RequestBackupCommand(_world.B.Id));

        Assert.False(again.IsSuccess);
        Assert.Equal("backup_in_progress", again.Error.Code);
        Assert.Equal([AuditActions.OrganizationBackupRequested, AuditActions.PlatformBackupRequested], audit.Actions());
        Assert.True(await _queue.WaitAsync(TimeSpan.Zero, token));
        await using var master = new MasterDbContext(_database.MasterOptions);
        var runs = await master.BackupRuns.AsNoTracking().ToListAsync(token);
        Assert.Equal(2, runs.Count);
        Assert.All(runs, r => Assert.Equal((BackupOutcome.Queued, BackupTrigger.Administrator, _world.Admin.Id), (r.Outcome, r.Trigger, r.RequestedById)));
    }

    [Fact]
    public async Task Two_requests_cannot_wait_for_the_same_backup()
    {
        var token = TestContext.Current.CancellationToken;
        await using var master = new MasterDbContext(_database.MasterOptions);
        master.BackupRuns.Add(new BackupRun(null, "platform", BackupTrigger.Administrator, null, DateTimeOffset.UtcNow));
        master.BackupRuns.Add(new BackupRun(null, "platform", BackupTrigger.Administrator, null, DateTimeOffset.UtcNow));

        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => master.SaveChangesAsync(token));

        Assert.True(DatabaseErrors.IsUniqueViolation(refused));
    }

    [Fact]
    public async Task Only_a_platform_administrator_asks_and_only_for_what_exists()
    {
        Assert.Equal(ErrorType.NotFound, (await As(_world.Admin).SendAsync(new RequestBackupCommand(Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await As(_world.StewardA).SendAsync(new RequestBackupCommand(_world.A.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await As(_world.StewardA).SendAsync(new ListBackupsQuery())).Failure());
        Assert.Equal(ErrorType.Forbidden, (await As(_world.StewardA).SendAsync(new GetBackupStatusQuery())).Failure());
    }

    [Fact]
    public async Task The_list_is_newest_first_filtered_and_names_who_asked_and_the_status_names_what_has_no_backup()
    {
        var token = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        await using (var master = new MasterDbContext(_database.MasterOptions))
        {
            var platform = new BackupRun(null, "platform", BackupTrigger.Administrator, _world.Admin.Id, now.AddMinutes(-10));
            platform.Succeed("platform-1", 2048, now, null, now);
            var organization = new BackupRun(_world.B.Id, "B", BackupTrigger.Operator, null, now.AddMinutes(-5));
            organization.Fail("disk full", null, null, now);
            master.BackupRuns.AddRange(platform, organization);
            await master.SaveChangesAsync(token);
        }

        var admin = As(_world.Admin);
        var all = (await admin.SendAsync(new ListBackupsQuery())).Ok();
        Assert.Equal([_world.B.Id, null], all.Items.Select(static r => r.OrganizationId));
        Assert.Equal(_world.Admin.FullName, all.Items[1].RequestedBy);
        Assert.Equal("platform-1", Assert.Single((await admin.SendAsync(new ListBackupsQuery { Platform = true })).Ok().Items).Folder);
        Assert.Equal("disk full", Assert.Single((await admin.SendAsync(new ListBackupsQuery { OrganizationId = _world.B.Id })).Ok().Items).Problem);

        var status = (await admin.SendAsync(new GetBackupStatusQuery())).Ok();
        Assert.Equal((false, 36), (status.ScheduleEnabled, status.WarnAfterHours));
        Assert.Null(status.Targets[0].OrganizationId);
        Assert.False(status.Targets[0].NeedsAttention);
        Assert.Equal(2048, status.Targets[0].NewestGood?.SizeBytes);
        var failed = Assert.Single(status.Targets, t => t.OrganizationId == _world.B.Id);
        Assert.True(failed.NeedsAttention);
        Assert.Null(failed.NewestGood);
        Assert.Equal(BackupOutcome.Failed, failed.Newest?.Outcome);
    }

    [Fact]
    public async Task The_list_is_sorted_by_every_column_and_what_a_backup_has_not_comes_last()
    {
        var token = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        await using (var master = new MasterDbContext(_database.MasterOptions))
        {
            var platform = new BackupRun(null, "platform", BackupTrigger.Scheduled, null, now.AddMinutes(-40));
            platform.Succeed("platform-1", 100, now.AddMinutes(-39), null, now);
            var incomplete = new BackupRun(_world.A.Id, "A", BackupTrigger.Scheduled, null, now.AddMinutes(-30));
            incomplete.Succeed("a-1", 300, now.AddMinutes(-20), "one file is gone", now);
            var failed = new BackupRun(_world.B.Id, "B", BackupTrigger.Scheduled, null, now.AddMinutes(-20));
            failed.Fail("disk full", null, null, now);
            var queued = new BackupRun(_world.A.Id, "A", BackupTrigger.Administrator, _world.Admin.Id, now.AddMinutes(-10));
            master.BackupRuns.AddRange(platform, incomplete, failed, queued);
            await master.SaveChangesAsync(token);
        }

        // 40 is the platform's, 30 and 10 those of A, 20 that of B: the minutes ago each began.
        Assert.Equal([40, 10, 30, 20], await SortedAsync("what", descending: false));
        Assert.Equal([20, 10, 30, 40], await SortedAsync("what", descending: true));
        Assert.Equal([40, 30, 20, 10], await SortedAsync("when", descending: false));
        Assert.Equal([10, 20, 30, 40], await SortedAsync("when", descending: true));
        Assert.Equal([40, 30, 10, 20], await SortedAsync("size", descending: false));
        Assert.Equal([30, 40, 10, 20], await SortedAsync("size", descending: true));
        Assert.Equal([10, 40, 30, 20], await SortedAsync("outcome", descending: false));
        Assert.Equal([20, 30, 40, 10], await SortedAsync("outcome", descending: true));
        Assert.Equal([40, 30, 10, 20], await SortedAsync("verified", descending: false));
        Assert.Equal([30, 40, 10, 20], await SortedAsync("verified", descending: true));

        async Task<List<int>> SortedAsync(string sortBy, bool descending)
        {
            var page = (await As(_world.Admin).SendAsync(new ListBackupsQuery { SortBy = sortBy, Descending = descending })).Ok();
            return [.. page.Items.Select(r => (int)Math.Round((now - r.StartedAt).TotalMinutes))];
        }
    }

    /// <summary>
    /// Builds the services of a user with those of the backups.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="audit">Records the audit entries, if the test reads them.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(ODC.Platform.Shared.Domain.Users.User user, RecordingAudit? audit = null)
        => _world.As(user, services =>
        {
            audit?.Register(services);
            services.AddSingleton(_ => _queue);
            services.AddSingleton(Options.Create(new BackupOptions()));
            services.AddScoped<BackupStatusReader>();
        });
}
