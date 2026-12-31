using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// A cabinet with the background jobs as production registers them, over the two real databases and a folder of files: the
/// registry, the rights, the audit, the encrypted storage, the seals and the runner are the real ones; the export and the
/// imports do what <see cref="Script"/> says. The people and the structure are those of <see cref="TwoOrganizations"/>,
/// with passwords, security stamps and memberships. Both organizations share one database here, so the jobs run in A.
/// </summary>
/// <remarks>
/// The clock of the services stands still until a test moves it (<see cref="Time"/>: the renewals, the longest duration,
/// the schedule); what the rows hold is counted by the clock of the database, so a test moves the rows (<see cref="SqlAsync"/>).
/// </remarks>
internal sealed class JobWorld : IDisposable
{
    /// <summary>
    /// The kind of the export and of the import that asks for no confirmation: production names both sides of the people alike too.
    /// </summary>
    public const string Kind = "tests.people";

    /// <summary>
    /// The kind of the import that asks for a fresh confirmation.
    /// </summary>
    public const string GuardedKind = "tests.guarded";

    /// <summary>
    /// The address the people of the tests work from.
    /// </summary>
    public const string Address = "203.0.113.7";

    /// <summary>
    /// The browser the people of the tests work with.
    /// </summary>
    public const string Browser = "odc-tests/1.0";

    /// <summary>
    /// The content of an imported file.
    /// </summary>
    public const string Sheet = "email;name\none@example.com;One\ntwo@example.com;Two\n";

    /// <summary>
    /// The databases of the test.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The folder of the files.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The services.
    /// </summary>
    private readonly ServiceProvider _provider;

    /// <summary>
    /// How many exports were ordered without a search of their own.
    /// </summary>
    private int _orders;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobWorld"/> class: the databases are emptied and filled anew.
    /// </summary>
    /// <param name="database">The databases of the test.</param>
    /// <param name="options">Changes the settings of the jobs.</param>
    /// <param name="configure">Adds services to the container.</param>
    public JobWorld(PostgresDatabase database, Action<JobOptions>? options = null, Action<IServiceCollection>? configure = null)
    {
        database.Reset();
        _database = database;
        People = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
        _provider = Build(options, configure);

        var keys = Get<FileKeys>();
        foreach (var organization in People.Master.Organizations.ToList())
        {
            organization.BeginCreation(null, null, keys.NewFor(organization.Id));
            organization.Activate();
        }

        foreach (var user in People.Master.Users.ToList())
        {
            user.PasswordHash = "a password";
            user.SecurityStamp = $"the stamp of {user.Email}";
        }

        People.Administrator.SetPermissions([Permissions.Administration.AllOrganizations, Permissions.Users.Export, Permissions.Users.Import]);
        People.Master.SaveChanges();
        foreach (var user in new[] { People.HrA, People.EmployeeA, People.EmployeeS, People.Shared, People.StewardA, People.Admin })
        {
            People.WorksElsewhere(user, People.A.Id);
        }

        foreach (var user in new[] { People.HrA, People.EmployeeB, People.Shared, People.HelpDeskB })
        {
            People.WorksElsewhere(user, People.B.Id);
        }
    }

    /// <summary>
    /// Gets the people and the structure.
    /// </summary>
    public TwoOrganizations People { get; }

    /// <summary>
    /// Gets what the export and the imports do.
    /// </summary>
    public JobScript Script { get; } = new();

    /// <summary>
    /// Gets the events of the jobs that ended.
    /// </summary>
    public FinishedJobs Finished { get; } = new();

    /// <summary>
    /// Gets the live messages.
    /// </summary>
    public RecordedLiveMessages Live { get; } = new();

    /// <summary>
    /// Gets the confirmation of the second factor of whoever works with the desk.
    /// </summary>
    public ScriptedStepUp StepUp { get; } = new();

    /// <summary>
    /// Gets the malware scanner.
    /// </summary>
    public ScriptedFileScanner Scanner { get; } = new();

    /// <summary>
    /// Gets the clock of the services.
    /// </summary>
    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    /// <summary>
    /// Gets what the runner logged.
    /// </summary>
    public RecordingLogger<JobRunner> RunnerLog { get; } = new();

    /// <summary>
    /// Gets what the desk logged.
    /// </summary>
    public RecordingLogger<JobDesk> DeskLog { get; } = new();

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Reads what a prepared file holds, decrypted.
    /// </summary>
    /// <param name="content">The opened file, which is closed.</param>
    /// <returns>The text.</returns>
    public static async Task<string> TextOfAsync(Stream content)
    {
        using var reader = new StreamReader(content);
        return await reader.ReadToEndAsync(Token);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _provider.Dispose();
        People.Dispose();
        _folder.Dispose();
    }

    /// <summary>
    /// Gets a service of the whole process.
    /// </summary>
    /// <typeparam name="T">The type asked for.</typeparam>
    /// <returns>The service.</returns>
    public T Get<T>()
        where T : notnull
        => _provider.GetRequiredService<T>();

    /// <summary>
    /// Reads the organization A (or another one) as the registry holds it now.
    /// </summary>
    /// <param name="id">The organization; A when it is null.</param>
    /// <returns>The organization.</returns>
    public async Task<Organization> OrganizationAsync(Guid? id = null)
    {
        await using var master = new MasterDbContext(_database.MasterOptions);
        var wanted = id ?? People.A.Id;
        return await master.Organizations.AsNoTracking().SingleAsync(o => o.Id == wanted, Token);
    }

    /// <summary>
    /// Works in the organization A as a person at their browser.
    /// </summary>
    /// <typeparam name="T">What the work answers.</typeparam>
    /// <param name="user">The person.</param>
    /// <param name="work">The work.</param>
    /// <returns>The answer.</returns>
    public async Task<T> ActAsync<T>(User user, Func<IServiceProvider, Task<T>> work)
    {
        var done = await Get<OrganizationScopes>().RunAsPersonAsync(await OrganizationAsync(), new PersonalWork(user.Id, "uk", null, SteppedUp: false, Address, Browser), work, Token);
        Assert.True(done.IsSuccess, done.Error?.Message);
        return done.Value;
    }

    /// <summary>
    /// Asks the desk of the jobs as a person.
    /// </summary>
    /// <typeparam name="T">What the desk answers.</typeparam>
    /// <param name="user">The person.</param>
    /// <param name="work">What is asked.</param>
    /// <returns>The answer.</returns>
    public Task<T> AtDeskAsync<T>(User user, Func<IJobDesk, Task<T>> work) => ActAsync(user, services => work(services.GetRequiredService<IJobDesk>()));

    /// <summary>
    /// Works in the organization A as the server.
    /// </summary>
    /// <typeparam name="T">What the work answers.</typeparam>
    /// <param name="work">The work.</param>
    /// <returns>The answer.</returns>
    public async Task<T> AsServerAsync<T>(Func<IServiceProvider, Task<T>> work) => await Get<OrganizationScopes>().RunAsync(await OrganizationAsync(), work);

    /// <summary>
    /// Asks the store of the jobs as the worker does.
    /// </summary>
    /// <typeparam name="T">What the store answers.</typeparam>
    /// <param name="work">What is asked.</param>
    /// <returns>The answer.</returns>
    public Task<T> InStoreAsync<T>(Func<JobStore, Task<T>> work) => AsServerAsync(services => work(services.GetRequiredService<JobStore>()));

    /// <summary>
    /// Tidies the jobs of the organization A up.
    /// </summary>
    /// <returns>The task.</returns>
    public Task TidyAsync() => AsServerAsync(async services =>
    {
        await services.GetRequiredService<JobHygiene>().TidyAsync(Token);
        return true;
    });

    /// <summary>
    /// Orders an export.
    /// </summary>
    /// <param name="user">Who orders it.</param>
    /// <param name="search">What is searched for (something of its own each time by default: the same export that still waits is not ordered twice).</param>
    /// <param name="requestKey">The key of the request.</param>
    /// <param name="kind">The kind, when it is not the one this cabinet knows.</param>
    /// <returns>The job, or why it was refused.</returns>
    public Task<Result<BackgroundJob>> TryOrderExportAsync(User user, string? search = null, Guid? requestKey = null, JobKind? kind = null)
        => ActAsync(user, services => services.GetRequiredService<JobOrders>().AddAsync(
            kind ?? Get<JobKinds>().FindReport(typeof(JobSheetQuery))!,
            JobJson.Write(new JobSheetQuery(search ?? (requestKey is null ? $"{Interlocked.Increment(ref _orders)}" : null))),
            "xlsx",
            null,
            steppedUp: false,
            requestKey,
            Token));

    /// <summary>
    /// Orders an export that is taken.
    /// </summary>
    /// <param name="user">Who orders it.</param>
    /// <param name="search">What is searched for.</param>
    /// <returns>The identifier of the job.</returns>
    public async Task<Guid> OrderExportAsync(User user, string? search = null)
    {
        var ordered = await TryOrderExportAsync(user, search);
        Assert.True(ordered.IsSuccess, ordered.Error?.Message);
        return ordered.Value.Id;
    }

    /// <summary>
    /// Orders an import.
    /// </summary>
    /// <param name="user">Who orders it.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="requestKey">The key of the request.</param>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="content">Its content.</param>
    /// <returns>The job, or why it was refused.</returns>
    public Task<Result<JobDto>> TryOrderImportAsync(User user, string kind = Kind, Guid? requestKey = null, string fileName = "people.csv", string content = Sheet)
        => ActAsync(user, async services =>
        {
            var bytes = Encoding.UTF8.GetBytes(content);
            using var stream = new MemoryStream(bytes);
            return await services.GetRequiredService<IImportDesk>().OrderAsync(kind, new FileUpload(stream, fileName, "text/csv", bytes.Length), new Dictionary<string, string> { ["mode"] = "add" }, requestKey, Token);
        });

    /// <summary>
    /// Orders an import that is taken.
    /// </summary>
    /// <param name="user">Who orders it.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The identifier of the job.</returns>
    public async Task<Guid> OrderImportAsync(User user, string kind = Kind)
    {
        var ordered = await TryOrderImportAsync(user, kind);
        Assert.True(ordered.IsSuccess, ordered.Error?.Message);
        return ordered.Value.Id;
    }

    /// <summary>
    /// Orders an import and has the worker check it.
    /// </summary>
    /// <param name="user">Who orders it.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The identifier of the job, which awaits the confirmation.</returns>
    public async Task<Guid> CheckedImportAsync(User user, string kind = Kind)
    {
        var id = await OrderImportAsync(user, kind);
        Assert.Equal(JobState.AwaitingConfirmation, (await RunNextAsync(JobLane.Imports)).State);
        return id;
    }

    /// <summary>
    /// Confirms a checked import.
    /// </summary>
    /// <param name="user">Who confirms it.</param>
    /// <param name="id">The job.</param>
    /// <returns>The job, or why it was refused.</returns>
    public Task<Result<JobDto>> ConfirmAsync(User user, Guid id) => AtDeskAsync(user, desk => desk.ConfirmAsync(id, Token));

    /// <summary>
    /// Orders an export and has the worker prepare it.
    /// </summary>
    /// <param name="user">Who orders it.</param>
    /// <returns>The identifier of the job, whose file is ready.</returns>
    public async Task<Guid> PreparedExportAsync(User user)
    {
        var id = await OrderExportAsync(user);
        Assert.Equal(JobState.Succeeded, (await RunNextAsync(JobLane.Exports)).State);
        return id;
    }

    /// <summary>
    /// Takes the next due job of a lane as a worker does.
    /// </summary>
    /// <param name="lane">The lane.</param>
    /// <returns>The job, or null when nothing is due.</returns>
    public Task<BackgroundJob?> ClaimAsync(JobLane lane) => InStoreAsync(store => store.ClaimAsync(lane, Get<JobKinds>().NamesOf(lane == JobLane.Imports ? JobDirection.Import : JobDirection.Export), Token));

    /// <summary>
    /// Runs one attempt of a taken job.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="stopping">Cancelled when the worker stops.</param>
    /// <returns>The job as the attempt left it.</returns>
    public async Task<BackgroundJob> RunAsync(BackgroundJob job, CancellationToken stopping)
    {
        await Get<JobRunner>().RunAsync(await OrganizationAsync(), job, stopping);
        return await JobAsync(job.Id);
    }

    /// <summary>
    /// Takes the next due job of a lane and runs one attempt of it.
    /// </summary>
    /// <param name="lane">The lane.</param>
    /// <returns>The job as the attempt left it.</returns>
    public async Task<BackgroundJob> RunNextAsync(JobLane lane)
    {
        var job = await ClaimAsync(lane);
        Assert.NotNull(job);
        return await RunAsync(job, Token);
    }

    /// <summary>
    /// Makes every waiting job due at once, whatever pause it was given.
    /// </summary>
    /// <returns>The task.</returns>
    public Task MakeDueAsync() => SqlAsync($"UPDATE background_jobs SET next_attempt_at = clock_timestamp() WHERE state = 'Queued'");

    /// <summary>
    /// Reads a job.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <returns>The row.</returns>
    public Task<BackgroundJob> JobAsync(Guid id) => ReadAsync(db => db.Set<BackgroundJob>().AsNoTracking().SingleAsync(j => j.Id == id, Token));

    /// <summary>
    /// Counts the jobs.
    /// </summary>
    /// <returns>The number of the rows.</returns>
    public Task<int> CountJobsAsync() => ReadAsync(static db => db.Set<BackgroundJob>().CountAsync(Token));

    /// <summary>
    /// Reads the organization's database.
    /// </summary>
    /// <typeparam name="T">What is read.</typeparam>
    /// <param name="read">The reading.</param>
    /// <returns>What was read.</returns>
    public async Task<T> ReadAsync<T>(Func<OrganizationDbContext, Task<T>> read)
    {
        await using var db = new OrganizationDbContext(_database.OrganizationOptions);
        return await read(db);
    }

    /// <summary>
    /// Writes into the organization's database past the application.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The task.</returns>
    public async Task SqlAsync(FormattableString statement)
    {
        await using var db = new OrganizationDbContext(_database.OrganizationOptions);
        await db.Database.ExecuteSqlAsync(statement, Token);
    }

    /// <summary>
    /// Writes into the organization's database past the application, from a place that cannot wait.
    /// </summary>
    /// <param name="statement">The statement.</param>
    public void Sql(FormattableString statement)
    {
        using var db = new OrganizationDbContext(_database.OrganizationOptions);
        db.Database.ExecuteSql(statement);
    }

    /// <summary>
    /// Changes an account in the master database.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="change">The change.</param>
    /// <returns>The task.</returns>
    public async Task ChangeAsync(User user, Action<User> change)
    {
        change(user);
        await People.Master.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Gives the role of the HR specialists other permissions.
    /// </summary>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The task.</returns>
    public async Task ChangeHrAsync(params string[] permissions)
    {
        People.Hr.SetPermissions(permissions);
        await People.Master.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Takes the membership of a person in the organization A away.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The task.</returns>
    public async Task EndMembershipAsync(User user)
    {
        await using var master = new MasterDbContext(_database.MasterOptions);
        await master.Memberships.Where(m => m.UserId == user.Id && m.OrganizationId == People.A.Id).ExecuteDeleteAsync(Token);
    }

    /// <summary>
    /// Suspends the organization A.
    /// </summary>
    /// <returns>The task.</returns>
    public async Task SuspendAsync()
    {
        (await People.Master.Organizations.SingleAsync(o => o.Id == People.A.Id, Token)).Suspend();
        await People.Master.SaveChangesAsync(Token);
        Get<OrganizationRegistry>().Invalidate();
    }

    /// <summary>
    /// Begins a maintenance that closes the whole cabinet.
    /// </summary>
    public void BeginMaintenance()
    {
        var now = Time.GetUtcNow();
        Get<MaintenanceState>().Show(new MaintenanceSnapshot(new MaintenanceWindow(MaintenanceMode.Full, now, now.AddHours(1), now, endsAutomatically: false, null, null, null, now, TimeSpan.FromHours(72))));
        Assert.True(Get<MaintenancePause>().IsOn);
    }

    /// <summary>
    /// Finds the entries of an action in the organization's trail.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>The entries.</returns>
    public Task<List<AuditEntry>> AuditAsync(string action) => ReadAsync(db => db.AuditEntries.AsNoTracking().Where(e => e.Action == action).OrderBy(static e => e.OccurredAt).ToListAsync(Token));

    /// <summary>
    /// Finds the files of the jobs of the organization A on the disk.
    /// </summary>
    /// <returns>Their paths from the folder of the tests.</returns>
    public IReadOnlyList<string> StoredFiles()
    {
        var jobs = string.Create(CultureInfo.InvariantCulture, $"orgs/{People.A.Id:N}/{JobFileReferences.StorageCategory}/");
        return [.. _folder.Files().Where(f => f.Contains(jobs, StringComparison.Ordinal))];
    }

    /// <summary>
    /// Reads a file as it lies on the disk.
    /// </summary>
    /// <param name="path">Its path from the folder of the tests.</param>
    /// <returns>The bytes.</returns>
    public Task<byte[]> ReadRawAsync(string path) => File.ReadAllBytesAsync(Path.Combine(_folder.Path, path), Token);

    /// <summary>
    /// Builds the services.
    /// </summary>
    /// <param name="options">Changes the settings of the jobs.</param>
    /// <param name="configure">Adds services to the container.</param>
    /// <returns>The container.</returns>
    private ServiceProvider Build(Action<JobOptions>? options, Action<IServiceCollection>? configure)
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection()
            .AddOptions()
            .AddLogging(FileLogProvider.AddTo)
            .AddMemoryCache()
            .AddHttpContextAccessor()
            .AddReporting()
            .AddProcessRole(ProcessRole.All)
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<ILogger<JobRunner>>(RunnerLog)
            .AddSingleton<ILogger<JobDesk>>(DeskLog)
            .AddSingleton<TimeProvider>(Time)
            .AddSingleton<IHostEnvironment>(_folder.Environment)
            .AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider())
            .AddSingleton(Script)
            .AddSingleton(Finished)
            .AddSingleton<ILiveMessages>(Live)
            .AddSingleton<IStepUp>(StepUp)
            .AddSingleton<IFileScanner>(Scanner)
            .AddSingleton<IStorageSpace>(People.Space)
            .Configure<MaintenanceOptions>(static o => o.ResumeSpreadSeconds = 0);

        // The tenancy, the rights and the audit.
        services.AddSingleton<AccessCache>()
            .AddSingleton<OrganizationSecrets>()
            .AddSingleton<OrganizationRegistry>()
            .AddSingleton<OrganizationSchema>()
            .AddSingleton<OrganizationScopes>()
            .AddSingleton<IAccountPermissions, AccountPermissions>()
            .AddSingleton<MaintenanceState>()
            .AddSingleton<MaintenancePause>()
            .AddSingleton<LogThrottle>()
            .AddScoped<OrganizationContext>()
            .AddScoped<Memberships>()
            .AddScoped<Catalog>()
            .AddScoped<PositionDirectory>()
            .AddScoped<IPermissionResolver, PermissionResolver>()
            .AddScoped<IAccessScope, AccessScope>()
            .AddScoped<ICurrentUser, CurrentUser>()
            .AddScoped<PendingAudit>()
            .AddScoped<PendingAuditInterceptor>()
            .AddScoped<IAuditLogger, AuditLogger>()
            .AddScoped(provider => new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(_database.MasterOptions)
                .AddInterceptors(provider.GetRequiredService<PendingAuditInterceptor>())
                .Options))
            .AddScoped(provider => new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>(_database.OrganizationOptions)
                .AddInterceptors(provider.GetRequiredService<PendingAuditInterceptor>())
                .Options))
            .AddScoped<IDomainEventSource>(static provider => provider.GetRequiredService<MasterDbContext>())
            .AddScoped<IDomainEventSource>(static provider => new OrganizationEvents(provider));

        // The files.
        services.AddSingleton<FileKeys>()
            .AddScoped<IFileStorage, LocalFileStorage>()
            .AddScoped<StorageQuota>()
            .AddSingleton<ScanFairness>()
            .AddScoped<IUploadScan, UploadScan>();

        // The service is asked by the tests directly; nothing starts it.
        services.AddSingleton<BackgroundJobService>();
        services.AddJobs(configuration);
        services.AddReportJob<JobSheetQuery>(Kind);
        services.AddImportJob<ScriptedImport>(Kind);
        services.AddImportJob<GuardedImport>(GuardedKind);
        services.AddMessaging(typeof(JobWorld).Assembly);
        if (options is not null)
        {
            services.Configure(options);
        }

        configure?.Invoke(services);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
