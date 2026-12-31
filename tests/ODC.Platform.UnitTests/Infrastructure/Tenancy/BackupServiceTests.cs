using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The scheduled backups, those asked for and their records on PostgreSQL; making a backup itself is scripted (the real one is
/// in the integration tests).
/// </summary>
public sealed class BackupServiceTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The clock: noon in Kyiv, after the hour of the schedule.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The settings.
    /// </summary>
    private readonly BackupOptions _options = new() { Schedule = new BackupScheduleOptions { Enabled = true } };

    /// <summary>
    /// The databases.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The scripted work.
    /// </summary>
    private readonly ScriptedWork _work;

    /// <summary>
    /// The services.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The address of the master.
    /// </summary>
    private readonly string _connection;

    /// <summary>
    /// Initializes a new instance of the <see cref="BackupServiceTests"/> class on emptied databases.
    /// </summary>
    /// <param name="database">The databases.</param>
    public BackupServiceTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        database.Reset();
        using (var master = new MasterDbContext(database.MasterOptions))
        {
            _connection = master.Database.GetConnectionString()!;
        }

        _work = new ScriptedWork(Root, _clock);
        _services = new ServiceCollection()
            .AddLogging()
            .AddDbContext<MasterDbContext>(options => database.UseMaster(options))
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton<IHostEnvironment>(_folder.Environment)
            .AddSingleton(Options.Create(new OrganizationOptions { BackupRoot = "backups" }))
            .AddSingleton(Options.Create(_options))
            .AddSingleton(new MasterDatabase(_connection, new DatabaseOptions { SeparateRole = false }))
            .AddSingleton<IBackupWork>(_work)
            .AddSingleton<BackupRunner>()
            .AddSingleton<BackupPruning>()
            .AddSingleton<BackupQueue>()
            .AddScoped<BackupStatusReader>()
            .AddSingleton<BackupService>()
            .BuildServiceProvider();
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the folder of the backups.
    /// </summary>
    private string Root => Path.Combine(_folder.Path, "backups");

    /// <summary>
    /// Gets what is tested.
    /// </summary>
    private BackupService Service => _services.GetRequiredService<BackupService>();

    /// <inheritdoc />
    public void Dispose()
    {
        _services.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_day_backs_up_the_platform_and_every_active_organization_once_and_a_failure_stops_nobody()
    {
        await AddOrganizationAsync("BAD");
        await AddOrganizationAsync("GOOD");
        await AddOrganizationAsync("SLEEPS", suspended: true);
        _work.Failures["BAD"] = "disk full: Password=hidden-value";

        Assert.Equal(3, await Service.RunOnceAsync(Token));
        Assert.Equal(0, await Service.RunOnceAsync(Token));

        // The platform last (review round 14, R5-E08): its database knows everybody the organizations' name.
        Assert.Equal(["BAD", "GOOD", "platform"], _work.Made);
        Assert.Equal(["GOOD", "platform"], _work.Verified);
        var runs = await RunsAsync();
        Assert.All(runs, static r => Assert.Equal(BackupTrigger.Scheduled, r.Trigger));
        var bad = Assert.Single(runs, static r => r.Code == "BAD");
        Assert.Equal((BackupOutcome.Failed, (string?)null), (bad.Outcome, bad.Folder));
        Assert.DoesNotContain("hidden-value", bad.Problem, StringComparison.Ordinal);
        var good = Assert.Single(runs, static r => r.Code == "GOOD");
        Assert.Equal(BackupOutcome.Succeeded, good.Outcome);
        Assert.NotNull(good.VerifiedAt);
        Assert.True(good.SizeBytes > 0);
        Assert.DoesNotContain(Path.DirectorySeparatorChar, good.Folder!);
        await using var master = new MasterDbContext(_database.MasterOptions);
        var actions = await master.AuditEntries.Select(static e => e.Action).ToListAsync(Token);
        Assert.Equal(
            [AuditActions.OrganizationBackupFailed, AuditActions.OrganizationBackupMade, AuditActions.PlatformBackupMade],
            actions.Order(StringComparer.Ordinal));

        _clock.Advance(TimeSpan.FromDays(1));
        _work.Failures.Clear();
        Assert.Equal(3, await Service.RunOnceAsync(Token));
    }

    [Fact]
    public async Task Only_the_server_that_holds_the_lock_works()
    {
        await using (var other = await MasterLocks.TakeAsync(_connection, MasterLocks.BackupWork, wait: false, Token))
        {
            Assert.NotNull(other);
            Assert.Equal(0, await Service.RunOnceAsync(Token));
            Assert.Empty(_work.Made);
        }

        Assert.Equal(1, await Service.RunOnceAsync(Token));
    }

    [Fact]
    public async Task Without_the_schedule_only_what_was_asked_for_is_made()
    {
        _options.Schedule.Enabled = false;
        Assert.Equal(0, await Service.RunOnceAsync(Token));
        await AddRunAsync(new BackupRun(null, "platform", BackupTrigger.Administrator, null, _clock.GetUtcNow()));

        Assert.Equal(1, await Service.RunOnceAsync(Token));

        var run = Assert.Single(await RunsAsync());
        Assert.Equal((BackupOutcome.Succeeded, BackupTrigger.Administrator), (run.Outcome, run.Trigger));
        Assert.NotNull(run.VerifiedAt);
        Assert.DoesNotContain(BackupSchedule.FolderSuffix, run.Folder, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_backup_a_stopped_server_left_is_recorded_as_interrupted_and_made_again()
    {
        var left = new BackupRun(null, "platform", BackupTrigger.Scheduled, null, _clock.GetUtcNow());
        left.Begin(_clock.GetUtcNow());
        await AddRunAsync(left);

        Assert.Equal(1, await Service.RunOnceAsync(Token));

        Assert.Equal([BackupOutcome.Succeeded, BackupOutcome.Interrupted], (await RunsAsync()).Select(static r => r.Outcome).Order());
    }

    [Fact]
    public async Task A_backup_that_does_not_read_is_a_failure_that_names_its_folder()
    {
        _work.Unreadable = true;

        Assert.Equal(1, await Service.RunOnceAsync(Token));

        var run = Assert.Single(await RunsAsync());
        Assert.Equal(BackupOutcome.Failed, run.Outcome);
        Assert.NotNull(run.Folder);
        Assert.Null(run.VerifiedAt);
    }

    [Fact]
    public async Task The_operators_backup_is_recorded_and_does_not_replace_the_scheduled_one()
    {
        var runner = _services.GetRequiredService<BackupRunner>();
        var made = await runner.RunAsync(BackupTarget.Platform, BackupTrigger.Operator, Token);
        _work.Failures["platform"] = "no";
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync(BackupTarget.Platform, BackupTrigger.Operator, Token));
        _work.Failures.Clear();

        var runs = await RunsAsync();
        Assert.Equal([BackupOutcome.Succeeded, BackupOutcome.Failed], runs.Select(static r => r.Outcome).Order());
        Assert.Contains(runs, r => r.Folder == Path.GetFileName(made.Folder) && r.VerifiedAt is null);
        Assert.Equal(1, await Service.RunOnceAsync(Token));
    }

    [Fact]
    public async Task Pruning_touches_only_scheduled_folders_of_that_very_organization()
    {
        _options.Schedule.KeepDaily = 1;
        _options.Schedule.KeepWeekly = 0;
        _options.Schedule.KeepMonthly = 0;
        var id = await AddOrganizationAsync("ORG");
        var now = _clock.GetUtcNow();
        var old = WriteBackup("org-20261201-000000-scheduled", id, now.AddDays(-24));
        var byHand = WriteBackup("org-20261130-000000", id, now.AddDays(-25));
        var foreign = WriteBackup("org-20261129-000000-scheduled", Guid.NewGuid(), now.AddDays(-26));
        var damaged = WriteBackup("org-20261128-000000-scheduled", id, now.AddDays(-27));
        await File.WriteAllTextAsync(Path.Combine(damaged, OrganizationBackups.ManifestFile), "{", Token);
        var named = WriteBackup("my-own-scheduled", id, now.AddDays(-28));
        var newest = WriteBackup("org-20261225-000000-scheduled", id, now);

        var deleted = await _services.GetRequiredService<BackupPruning>().PruneAsync(new BackupTarget(id, "ORG"), Token);

        Assert.Equal(["org-20261201-000000-scheduled"], deleted);
        Assert.False(Directory.Exists(old));
        Assert.All([byHand, foreign, damaged, named, newest], static folder => Assert.True(Directory.Exists(folder)));
        Assert.Empty(Directory.EnumerateDirectories(Root, "*" + OrganizationBackups.TemporarySuffix));
    }

    [Fact]
    public async Task What_a_killed_backup_left_goes_with_the_next_pruning()
    {
        // Review round 14 (R5-E05): the folder has the size of a whole backup, and nothing ever deleted it.
        var id = await AddOrganizationAsync("ORG");
        var now = _clock.GetUtcNow();
        _ = WriteBackup("org-20261225-000000-scheduled", id, now);
        var left = WriteUnfinished("org-20201201-000000-scheduled");
        var byHand = WriteUnfinished("org-20201201-000000");
        var underWay = WriteUnfinished("fund-20261225-000500-scheduled");

        _ = await _services.GetRequiredService<BackupPruning>().PruneAsync(new BackupTarget(id, "ORG"), Token);

        Assert.False(Directory.Exists(left), "The rest of a killed backup stays.");
        Assert.All([byHand, underWay], static folder => Assert.True(Directory.Exists(folder)));
    }

    [Fact]
    public async Task What_a_killed_backup_left_goes_also_while_every_backup_fails()
    {
        // The rest of killed backups may be what fills the disk.
        var left = WriteUnfinished("platform-20261223-000000-scheduled");
        _work.Failures["platform"] = "no space left on device";

        Assert.Equal(1, await Service.RunOnceAsync(Token));

        Assert.False(Directory.Exists(left));
    }

    [Fact]
    public async Task What_is_missing_old_or_failed_needs_attention()
    {
        var id = await AddOrganizationAsync("ORG");
        Assert.Equal([true, true], await AttentionAsync());

        _ = await Service.RunOnceAsync(Token);
        Assert.Equal([false, false], await AttentionAsync());

        _clock.Advance(TimeSpan.FromHours(1));
        var failed = new BackupRun(id, "ORG", BackupTrigger.Operator, null, _clock.GetUtcNow());
        failed.Fail("no", null, null, _clock.GetUtcNow());
        await AddRunAsync(failed);
        Assert.Equal([false, true], await AttentionAsync());
        Assert.Equal([false, false], await AttentionAsync(BackupTrigger.Scheduled));

        _clock.Advance(TimeSpan.FromHours(_options.WarnAfterHours));
        Assert.Equal([true, true], await AttentionAsync(BackupTrigger.Scheduled));
    }

    [Fact]
    public async Task Records_of_a_year_ago_go()
    {
        _options.Schedule.Enabled = false;
        var old = new BackupRun(null, "platform", BackupTrigger.Operator, null, _clock.GetUtcNow().AddDays(-366));
        old.Succeed("platform-1", 1, null, null, _clock.GetUtcNow().AddDays(-366));
        await AddRunAsync(old);

        _ = await Service.RunOnceAsync(Token);

        Assert.Empty(await RunsAsync());
    }

    [Fact]
    public async Task A_failed_backup_whose_folder_stands_is_told_of_as_long_as_it_stands()
    {
        // Review R5-F05: without its record the folder passes for a sound backup.
        _options.Schedule.Enabled = false;
        var then = _clock.GetUtcNow().AddDays(-366);
        var folder = WriteBackup("platform-20251224-000000-scheduled", Guid.NewGuid(), then);
        var failed = new BackupRun(null, "platform", BackupTrigger.Scheduled, null, then);
        failed.Fail("unreadable", Path.GetFileName(folder), null, then);
        await AddRunAsync(failed);

        _ = await Service.RunOnceAsync(Token);
        Assert.Equal(failed.Id, Assert.Single(await RunsAsync()).Id);

        // The service cleans once a day.
        Directory.Delete(folder, recursive: true);
        _clock.Advance(TimeSpan.FromDays(1));
        _ = await Service.RunOnceAsync(Token);
        Assert.Empty(await RunsAsync());
    }

    [Fact]
    public async Task A_folder_somebody_holds_open_keeps_no_other_from_going()
    {
        // Review R5-F05: the first folder that could not be deleted ended the pruning.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "An open file keeps a folder only on Windows.");
        _options.Schedule.KeepDaily = 1;
        _options.Schedule.KeepWeekly = 0;
        _options.Schedule.KeepMonthly = 0;
        var id = await AddOrganizationAsync("ORG");
        var now = _clock.GetUtcNow();
        var held = WriteBackup("org-20261201-000000-scheduled", id, now.AddDays(-24));
        var other = WriteBackup("org-20261202-000000-scheduled", id, now.AddDays(-23));
        _ = WriteBackup("org-20261225-000000-scheduled", id, now);

        IReadOnlyList<string> deleted;
        await using (new FileStream(Path.Combine(held, OrganizationBackups.ManifestFile), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            deleted = await _services.GetRequiredService<BackupPruning>().PruneAsync(new BackupTarget(id, "ORG"), Token);
        }

        Assert.Equal([Path.GetFileName(other)], deleted);
        Assert.True(Directory.Exists(held));
    }

    /// <summary>
    /// Writes the folder of a backup with nothing but a manifest.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="organization">The organization its manifest names.</param>
    /// <param name="at">When it was made.</param>
    /// <returns>The folder.</returns>
    private string WriteBackup(string name, Guid organization, DateTimeOffset at)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Root, name)).FullName;
        var manifest = new BackupManifest(3, Guid.NewGuid(), organization, "ORG", "Організація", "odc_org_org", null, at, null, null, []);
        File.WriteAllBytes(Path.Combine(folder, OrganizationBackups.ManifestFile), JsonSerializer.SerializeToUtf8Bytes(manifest, BackupFolder.Json));
        return folder;
    }

    /// <summary>
    /// Writes what a killed backup leaves.
    /// </summary>
    /// <param name="name">The name it would have got.</param>
    /// <returns>The folder.</returns>
    private string WriteUnfinished(string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Root, name + OrganizationBackups.TemporarySuffix)).FullName;
        File.WriteAllText(Path.Combine(folder, OrganizationBackups.DumpFile), "half");
        return folder;
    }

    /// <summary>
    /// Registers an organization created long ago.
    /// </summary>
    /// <param name="code">Its code.</param>
    /// <param name="suspended">Whether it is suspended.</param>
    /// <returns>Its identifier.</returns>
    private async Task<Guid> AddOrganizationAsync(string code, bool suspended = false)
    {
        var organization = new Organization(Guid.CreateVersion7(), code, code, "odc_org_" + code.ToLowerInvariant()) { CreatedAt = _clock.GetUtcNow().AddDays(-100) };
        if (suspended)
        {
            organization.Suspend();
        }

        await using var master = new MasterDbContext(_database.MasterOptions);
        master.Organizations.Add(organization);
        await master.SaveChangesAsync(Token);
        return organization.Id;
    }

    /// <summary>
    /// Keeps a record.
    /// </summary>
    /// <param name="run">The record.</param>
    /// <returns>A task.</returns>
    private async Task AddRunAsync(BackupRun run)
    {
        await using var master = new MasterDbContext(_database.MasterOptions);
        master.BackupRuns.Add(run);
        await master.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Reads every record.
    /// </summary>
    /// <returns>The records.</returns>
    private async Task<List<BackupRun>> RunsAsync()
    {
        await using var master = new MasterDbContext(_database.MasterOptions);
        return await master.BackupRuns.AsNoTracking().ToListAsync(Token);
    }

    /// <summary>
    /// Reads what needs attention.
    /// </summary>
    /// <param name="only">Only the backups begun so.</param>
    /// <returns>The platform's answer, then the organizations'.</returns>
    private async Task<List<bool>> AttentionAsync(BackupTrigger? only = null)
    {
        await using var scope = _services.CreateAsyncScope();
        var statuses = await scope.ServiceProvider.GetRequiredService<BackupStatusReader>().ReadAllAsync(only, Token);
        return statuses.ConvertAll(static s => s.NeedsAttention);
    }

    /// <summary>
    /// Makes folders with one file instead of backups.
    /// </summary>
    /// <param name="root">Where.</param>
    /// <param name="clock">The clock.</param>
    private sealed class ScriptedWork(string root, TimeProvider clock) : IBackupWork
    {
        /// <summary>
        /// Gets what fails, with the message.
        /// </summary>
        public Dictionary<string, string> Failures { get; } = [];

        /// <summary>
        /// Gets what was begun.
        /// </summary>
        public List<string> Made { get; } = [];

        /// <summary>
        /// Gets what was read back.
        /// </summary>
        public List<string> Verified { get; } = [];

        /// <summary>
        /// Gets or sets a value indicating whether no backup reads.
        /// </summary>
        public bool Unreadable { get; set; }

        /// <inheritdoc />
        public Task<BackupResult> MakeAsync(BackupTarget target, bool scheduled, CancellationToken cancellationToken)
        {
            Made.Add(target.Code);
            if (Failures.TryGetValue(target.Code, out var failure))
            {
                throw new InvalidOperationException(failure);
            }

            var name = string.Create(CultureInfo.InvariantCulture, $"{target.Code}-{clock.GetUtcNow():yyyyMMdd-HHmmss}-{Made.Count}{(scheduled ? BackupSchedule.FolderSuffix : string.Empty)}");
            var folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            File.WriteAllText(Path.Combine(folder, "database.dump"), "content");
            return Task.FromResult(new BackupResult(folder, []));
        }

        /// <inheritdoc />
        public Task VerifyAsync(BackupTarget target, string folder, CancellationToken cancellationToken)
        {
            if (Unreadable)
            {
                throw new InvalidOperationException("The dump does not read.");
            }

            Verified.Add(target.Code);
            return Task.CompletedTask;
        }
    }
}
