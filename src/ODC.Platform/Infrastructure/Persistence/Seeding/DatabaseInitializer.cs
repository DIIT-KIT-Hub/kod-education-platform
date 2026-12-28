using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;

namespace ODC.Platform.Infrastructure.Persistence.Seeding;

/// <summary>
/// Applies the migrations of the master database and of every organization's database and creates the mandatory initial
/// data: predefined roles and the default unit types (master database), the first organization (the registry and its own
/// database) and the first administrator with the position there. Optionally creates demo data: a second organization
/// (the charity fund), the structures and staff; the modules seed theirs (<see cref="IModuleSeed"/>). Brings the organizations' copies of the members' accounts
/// (<see cref="Member"/>) up to date on every start.
/// </summary>
/// <param name="db">The master database (the application's connection).</param>
/// <param name="master">The master database's accounts (its owner migrates it).</param>
/// <param name="admin">Creates the master's application role and sets its privileges.</param>
/// <param name="scopeFactory">Creates the scopes of the organizations prepared in parallel.</param>
/// <param name="provisioning">Creates organizations.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="schema">Marks the organizations whose preparation failed.</param>
/// <param name="memberships">The memberships of accounts.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="options">The seed options.</param>
/// <param name="organizationOptions">The settings of the organizations' databases.</param>
/// <param name="databaseOptions">The pools of the master database and the log.</param>
/// <param name="backupOptions">The settings of the backups (whether they are made by a schedule).</param>
/// <param name="antivirusOptions">The settings of the malware scanner (whether there is one).</param>
/// <param name="configuration">The configuration (whether the log has a database of its own).</param>
/// <param name="emailOptions">The e-mail settings (the address of the activation page).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="seeds">The demo data of the modules.</param>
/// <param name="environment">The host environment (demo accounts, no scheduled backups and no scanner are expected only in
/// Development).</param>
/// <param name="logger">The logger.</param>
/// <param name="processRole">What this process does: each warning of a missing protection comes from the process it is about.
/// Null (a container without a role, as of a test) is a process that does everything.</param>
public sealed partial class DatabaseInitializer(
    MasterDbContext db,
    MasterDatabase master,
    OrganizationDatabaseAdmin admin,
    IServiceScopeFactory scopeFactory,
    OrganizationProvisioning provisioning,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    OrganizationSchema schema,
    Memberships memberships,
    UserManager<User> userManager,
    IOptions<SeedOptions> options,
    IOptions<OrganizationOptions> organizationOptions,
    IOptions<DatabaseOptions> databaseOptions,
    IOptions<BackupOptions> backupOptions,
    IOptions<AntivirusOptions> antivirusOptions,
    IConfiguration configuration,
    IOptions<EmailOptions> emailOptions,
    TimeProvider timeProvider,
    IEnumerable<IModuleSeed> seeds,
    IHostEnvironment environment,
    ILogger<DatabaseInitializer> logger,
    IProcessRole? processRole = null)
{
    /// <summary>
    /// The oldest PostgreSQL server the cabinet runs on (<c>server_version_num</c> of 19.0; review R5-N10): the
    /// only major release every test runs on (the owner's decision of 2026-12-23).
    /// </summary>
    public const int MinimumServerVersion = 190000;

    /// <summary>
    /// How many of the accounts whose erased data came back the critical line of the start names (the operator's
    /// <c>migrate</c> prints them all).
    /// </summary>
    private const int ReturnedErasuresNamed = 20;

    /// <summary>
    /// How far the clocks of the application and of the PostgreSQL server may differ before the start warns.
    /// </summary>
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The default unit types created for an empty catalog: code, name, organization flag, icon, description.
    /// </summary>
    private static readonly (string Code, string Name, bool IsOrganization, string Icon, string Description)[] DefaultUnitTypes =
    [
        ("ORGANIZATION", "Організація", true, "building-2", "Самостійна організація: компанія, установа, заклад, фонд, громадська організація."),
        ("DEPARTMENT", "Департамент", false, "layers", "Великий підрозділ, що об'єднує управління, відділи чи служби."),
        ("DIRECTORATE", "Управління", false, "briefcase", "Підрозділ, що об'єднує кілька відділів або керує напрямом діяльності."),
        ("DIVISION", "Відділ", false, "users", "Базовий структурний підрозділ."),
        ("SECTOR", "Сектор", false, "folder-tree", "Невеликий підрозділ у складі відділу."),
        ("SERVICE", "Служба", false, "settings", "Функціональна служба: канцелярія, підтримка, охорона праці тощо."),
        ("TEAM", "Група / команда", false, "network", "Робоча або проєктна група."),
        ("BRANCH", "Філія / представництво", false, "map-pin", "Відокремлений підрозділ організації в іншому місці."),
    ];

    /// <summary>
    /// Gets what <see cref="InitializeAsync"/> did to finish a restore of the platform that was cut off (none: there was
    /// none to finish), so the operator's <c>migrate</c> shows what was cancelled and erased (review R5-D07).
    /// </summary>
    public PlatformRestoreOutcome? FinishedRestore { get; private set; }

    /// <summary>
    /// Gets the accounts the record of the erased accounts names whose data <see cref="InitializeAsync"/> found in the
    /// master again (review R5-D02): the databases are older than the record — the cluster was restored physically to an
    /// earlier moment —, and nothing in them knows of what was erased, or decided, since. The start says so in a critical
    /// line and the operator's <c>migrate</c> prints them; nobody is erased by it.
    /// </summary>
    public IReadOnlyList<Guid> ReturnedErasures { get; private set; } = [];

    /// <summary>
    /// Why a PostgreSQL server of this version cannot serve the cabinet (review R5-N10): nothing tests the cabinet on an
    /// older one, and below 16 even the grants of roles it relies on — <c>CREATEROLE</c> without a superuser, the options of
    /// a membership (<c>SET</c>, <c>INHERIT</c>, <c>ADMIN</c>) — follow other rules.
    /// </summary>
    /// <param name="serverVersionNumber">The server's <c>server_version_num</c> (e.g. 180007, 190000).</param>
    /// <returns>The reason to stop, or <see langword="null"/> when the version will do.</returns>
    public static string? ServerVersionRefusal(int serverVersionNumber)
        => serverVersionNumber >= MinimumServerVersion
            ? null
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The PostgreSQL server is version {serverVersionNumber / 10000}.{serverVersionNumber % 10000} (server_version_num {serverVersionNumber}); the cabinet needs PostgreSQL 19 or newer, the release it is tested on. Upgrade the server (docs/DEPLOYMENT.md).");

    /// <summary>
    /// Applies migrations and seeds the data.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the database is ready.</returns>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        // A new server's first start: the master database is created by the administration account and owned by the
        // owner of ConnectionStrings:Database (review R5-N07), which has no CREATEDB. An existing master is opened first
        // and the server's maintenance database is left alone (review R5-Z03).
        if (await admin.EnsureMasterDatabaseAsync(master, cancellationToken))
        {
            LogMasterCreated(logger, master.DatabaseName);
        }

        // Several servers starting at once take turns: the start creates roles, migrates and seeds, none of which may
        // run twice at the same time. The lock is always the master's own, on a session of its own like every other
        // lock, and confirmed before the steps that change what another start may be changing (review R5-Z02).
        // A server older than PostgreSQL 19 stops the start here, before anything is asked of it (reviews R5-N10, R5-A01).
        await using var startLock = await TakeStartLockAsync(cancellationToken);

        // A restore of the platform cut off before its dump went in left a marker beside an empty master: migrated, the
        // master would hold empty tables, which the restore run again refuses, while the backup is intact (review
        // R5-D01). Nor is a master taken for a restored one by a marker that does not record that the dump went in
        // (review R5-D06). Either stops the start here, before anything is created, saying what the operator does.
        await using (var unfinished = scopeFactory.CreateAsyncScope())
        {
            await unfinished.ServiceProvider.GetRequiredService<PlatformRestoreCompletion>().EnsureDumpWentInAsync(cancellationToken);
        }

        // The master is migrated by its owner, then its application role gets its password and privileges, and only then
        // does anything open the application's connection (review R5-Q05). What that role left in the master while it could
        // create there would run with the owner's rights: it is refused before the migration (review R2-B01).
        await admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken);
        await using (var owner = master.OwnerContext(TimeSpan.FromSeconds(organizationOptions.Value.MigrationTimeoutSeconds)))
        {
            await KnownMigrations.EnsureAsync(owner.Database, owner.Database.GetDbConnection().Database, cancellationToken);
            await startLock.EnsureHeldAsync(cancellationToken);
            await owner.Database.MigrateAsync(cancellationToken);
        }

        await startLock.EnsureHeldAsync(cancellationToken);
        await PrepareMasterRoleAsync(cancellationToken);

        // A restore of the platform cut off after its dump got in: the copy's sign-ins, its decided deletions and the
        // accounts erased since go before anything reads or serves them (reviews R5-C02, R5-C03, R5-C06).
        await using (var restores = scopeFactory.CreateAsyncScope())
        {
            FinishedRestore = await restores.ServiceProvider.GetRequiredService<PlatformRestoreCompletion>().SettleAsync(startLock, cancellationToken);
        }

        await ReportServerVersionAsync(cancellationToken);
        await ReportPowersAsync(cancellationToken);
        await ReportConnectionBudgetAsync(cancellationToken);
        await ReportLocaleAsync(cancellationToken);
        await ReportUnsafeSettingsAsync(cancellationToken);
        await ReportDemoAccountsAsync(cancellationToken);
        ReportMissingProtections();
        await ReportClocksAsync(cancellationToken);
        ReportBackupRoot();

        // The key of the platform's files exists, or is created now (audited) before anything encrypts with it; a master
        // database without it while files, archives or rows encrypted with one exist stops the start here with the
        // explanation (review R5-V07, PlatformKeyMissingException).
        await startLock.EnsureHeldAsync(cancellationToken);
        await using (var keys = scopeFactory.CreateAsyncScope())
        {
            await keys.ServiceProvider.GetRequiredService<FileKeys>().GetPlatformKeyAsync(cancellationToken);

            // The key of the audit chains too, before anything writes an entry the chain takes in (created and audited the
            // first time; a lost one is replaced and logged as critical: AuditChainKeys).
            await keys.ServiceProvider.GetRequiredService<AuditChainKeys>().GetAsync(cancellationToken);
        }

        // A master older than the record of the erased accounts — the cluster restored physically to an earlier moment, a
        // copy of the database put back by hand — holds the data of the people erased since, and nothing in it says so
        // (review R5-D02; a restore of the platform's own backup erased them again above). The start tells, before the
        // organizations are prepared and anything is served; it erases nobody by itself.
        await TryInitializeAsync("comparison with the record of erased accounts", async () =>
        {
            await using var erasures = scopeFactory.CreateAsyncScope();
            ReturnedErasures = await erasures.ServiceProvider.GetRequiredService<ErasureLedger>().FindReturnedAsync(cancellationToken);
            if (ReturnedErasures.Count > 0)
            {
                LogErasuresReturned(logger, ReturnedErasures.Count, string.Join(", ", ReturnedErasures.Take(ReturnedErasuresNamed)));
            }
        });

        var roles = await SeedRolesAsync(cancellationToken);
        var types = await SeedUnitTypesAsync(cancellationToken);
        var root = await SeedRootAsync(types, cancellationToken);

        // Each organization is prepared under its own lifecycle lock, so the start's is confirmed once before them all
        // and once before the seeding that follows.
        await startLock.EnsureHeldAsync(cancellationToken);
        await PrepareOrganizationsAsync(types, cancellationToken);
        await startLock.EnsureHeldAsync(cancellationToken);

        // The chain of every trail begins before the requests: the entries written before it (by an earlier version, by
        // this start) are taken in by their moments, so the oldest come first and the archive can take them.
        await TryInitializeAsync("audit chains", async () =>
        {
            await using var chains = scopeFactory.CreateAsyncScope();
            await chains.ServiceProvider.GetRequiredService<AuditTrails>().BeginAllAsync(cancellationToken);
        });

        // The record of the erased accounts a restore of an older backup reads: those an earlier version erased, or a
        // command that ended before it wrote its line (review R5-C03).
        await TryInitializeAsync("record of erased accounts", async () =>
        {
            await using var erasures = scopeFactory.CreateAsyncScope();
            await erasures.ServiceProvider.GetRequiredService<ErasureLedger>().CompleteAsync(cancellationToken);
        });

        // The addresses of accounts made before the cabinet's rule of addresses (review R1-Z04): after the organizations,
        // whose copies of the accounts follow.
        await TryInitializeAsync("addresses", async () =>
        {
            await using var addresses = scopeFactory.CreateAsyncScope();
            await addresses.ServiceProvider.GetRequiredService<StoredAddresses>().NormalizeAsync(cancellationToken);
        });

        // The steps below need the first organization's database: when it is down, the cabinet still starts (the other
        // organizations work) and the next start finishes them.
        await TryInitializeAsync("administrator", () => SeedAdministratorAsync(root, roles[SystemRoles.Administrator], cancellationToken));
        if (options.Value.DemoData)
        {
            await TryInitializeAsync("demo", async () =>
            {
                var volume = options.Value.DemoVolume;
                var demoUnits = DemoPopulation.UnitsOf(volume);
                var organizations = await SeedDemoOrganizationsAsync(demoUnits, types, cancellationToken);
                var units = await SeedDemoUnitsAsync(root, organizations, demoUnits, types, cancellationToken);
                await SeedDemoStaffAsync(root, units, roles, DemoPopulation.StaffOf(volume), cancellationToken);
            });
            foreach (var seed in seeds)
            {
                await TryInitializeAsync(seed.GetType().Name, () => seed.SeedDemoAsync(cancellationToken));
            }
        }
    }

    /// <summary>
    /// Creates or repairs the master database's application role and sets its privileges as the owner (review R5-Q05):
    /// every start after the master's migration, and the operator's commands before they use the master (they run without
    /// the start: a rotated owner's password or a master the service never started on still lets them connect). Nothing
    /// happens when the master has no role of its own (<see cref="MasterDatabase.SharedReason"/>).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task PrepareMasterRoleAsync(CancellationToken cancellationToken)
        => PrepareMasterRoleAsync(onlyAdd: false, cancellationToken);

    /// <summary>
    /// Repairs the master's application role for an operator's command (<see cref="PrepareMasterRoleAsync(CancellationToken)"/>)
    /// under the start's lock (review R4-X03): a server starting at the same moment changes the same role's password,
    /// connection limit and privileges, and the two would otherwise meet as <c>tuple concurrently updated</c>, a refused
    /// password (28P01) or too many connections (53300). The command waits for a start under way; the lock ends with the
    /// repair. A command never runs against a master a newer version migrated (<see cref="KnownMigrations"/>, review
    /// R2-Y04 = R5-Y02), but it may be of a newer version than the servers still running, before its own <c>migrate</c>
    /// (review R5-Z05). So it only adds what its own model needs and takes nothing away — no privilege, no connection of
    /// the role's limit: what the role may no longer do is decided by a start, which migrates the master first.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RepairMasterRoleAsync(CancellationToken cancellationToken)
    {
        await using var startLock = await TakeStartLockAsync(cancellationToken);
        await admin.SecureMasterAsync(master, onlyAdd: true, cancellationToken);
        await using (var owner = master.OwnerContext(TimeSpan.FromSeconds(organizationOptions.Value.MigrationTimeoutSeconds)))
        {
            await KnownMigrations.EnsureAsync(owner.Database, owner.Database.GetDbConnection().Database, cancellationToken);
        }

        await PrepareMasterRoleAsync(onlyAdd: true, cancellationToken);
    }

    /// <summary>
    /// Brings a master restored from a backup to this version and prepares its application role (<c>restore platform</c>,
    /// audit finding DB-06), as the first steps of a start do; the rest of the start follows with the next one.
    /// </summary>
    /// <param name="held">The start's lock the command holds.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task PrepareRestoredMasterAsync(MasterLock held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(held);
        await admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken);
        await using (var owner = master.OwnerContext(TimeSpan.FromSeconds(organizationOptions.Value.MigrationTimeoutSeconds)))
        {
            await KnownMigrations.EnsureAsync(owner.Database, owner.Database.GetDbConnection().Database, cancellationToken);
            await held.EnsureHeldAsync(cancellationToken);
            await owner.Database.MigrateAsync(cancellationToken);
            try
            {
                // A dump carries no statistics of the planner.
                await owner.Database.ExecuteSqlRawAsync("ANALYZE", cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogNotAnalyzed(logger, exception);
            }
        }

        await PrepareMasterRoleAsync(cancellationToken);
    }

    /// <summary>
    /// Holds the start's lock for an operator's command that must not meet a start (<c>platform-key lost --yes</c>, review
    /// R5-Y01): a start waits until it is given back.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lock; disposing it gives it back. The command confirms it before every step that cannot be undone
    /// (<see cref="MasterLock.EnsureHeldAsync"/>).</returns>
    public Task<MasterLock> HoldStartLockAsync(CancellationToken cancellationToken)
        => TakeStartLockAsync(cancellationToken);

    /// <summary>
    /// Prepares the organizations whose preparation a start put off because another operation held their lifecycle lock
    /// (review R4-Y04, <see cref="OrganizationSchema.Deferred"/>): each whose lock is free now, without waiting; one still
    /// held waits for the next round. The background work calls it every round.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were prepared now.</returns>
    public async Task<int> PrepareDeferredAsync(CancellationToken cancellationToken)
    {
        var deferred = schema.GetDeferredOrganizations();
        if (deferred.Count == 0)
        {
            return 0;
        }

        var (typeId, all) = await ReadForPreparationAsync(cancellationToken);
        var prepared = 0;
        foreach (var id in deferred)
        {
            var order = all.FindIndex(o => o.Id == id);
            var code = order >= 0 ? all[order].Code : id.ToString();
            try
            {
                if (await PrepareAsync(id, typeId, Math.Max(order, 0), TimeSpan.Zero, reportDeferral: false, recheck: false, cancellationToken))
                {
                    prepared++;
                    LogPreparedAgain(logger, code);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                schema.Failed(id);
                LogPrepareFailed(logger, code, exception);
            }
        }

        AnnouncePrepared(prepared);
        return prepared;
    }

    /// <summary>
    /// Looks again at organizations this process marked failed: somebody may have repaired them since — a resume another
    /// server answered, the operator's <c>migrate</c> or <c>restore</c>, a repair in PostgreSQL —, and only this process can
    /// take its own mark off. Each under its lifecycle lock, taken without waiting (one that is held is put off:
    /// <see cref="PrepareDeferredAsync"/> goes on once it is free): a database that serves with the latest schema is only
    /// checked, any other is prepared as a start would. One that is not active is left as it is — nothing serves it, and
    /// its resumption or its next check settles it.
    /// </summary>
    /// <param name="ids">The organizations to look at now.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those whose preparation failed again.</returns>
    public async Task<IReadOnlyCollection<Guid>> RecheckFailedAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var (typeId, all) = await ReadForPreparationAsync(cancellationToken);
        var failed = new List<Guid>();
        var prepared = 0;
        foreach (var id in ids)
        {
            var order = all.FindIndex(o => o.Id == id);
            if (order >= 0 && !all[order].IsActive)
            {
                continue;
            }

            var code = order >= 0 ? all[order].Code : id.ToString();
            try
            {
                if (await PrepareAsync(id, typeId, Math.Max(order, 0), TimeSpan.Zero, reportDeferral: false, recheck: true, cancellationToken) && !schema.GetFailedOrganizations().Contains(id))
                {
                    prepared++;
                    LogPreparedAgain(logger, code);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                schema.Failed(id);
                failed.Add(id);
                LogStillFailing(logger, code, exception);
            }
        }

        AnnouncePrepared(prepared);
        return failed;
    }

    /// <summary>
    /// Logs that the start created the master database (review R5-N07).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="database">The database's name.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The master database {Database} did not exist: the administration account created it, owned by the account of ConnectionStrings:Database")]
    private static partial void LogMasterCreated(ILogger logger, string database);

    /// <summary>
    /// Logs that an organization whose preparation was put off (review R4-Y04) or failed is prepared.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The organization {Code}, whose preparation was put off or failed, is prepared and available again")]
    private static partial void LogPreparedAgain(ILogger logger, string code);

    /// <summary>
    /// Logs that an organization this process marked failed cannot be prepared yet.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The database of the organization {Code} still cannot be prepared; it stays unavailable and is tried again later")]
    private static partial void LogStillFailing(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Logs why a check of an organization marked failed goes on to its whole preparation.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">What the check met.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "The database of the organization {Code} does not serve as it is; preparing it")]
    private static partial void LogCheckFailed(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Logs that every account of the server may connect to the master (audit DB-05) and the start could not change it.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="database">The master database.</param>
    /// <param name="remedy">The statements that close it.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Every account of the PostgreSQL server may connect to the master database {Database} (CONNECT or TEMPORARY of PUBLIC), the roles of every organization too, and the account of ConnectionStrings:Database does not own the database, so the start cannot take that back. Let the database's owner or a superuser run: {Remedy} (docs/DEPLOYMENT.md)")]
    private static partial void LogMasterOpen(ILogger logger, string database, string remedy);

    /// <summary>
    /// Logs that the owner's account of the master database holds powers it does not need.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The master database's owner account (ConnectionStrings:Database) holds SUPERUSER, CREATEDB, CREATEROLE, REPLICATION or BYPASSRLS: a stolen password could create, drop or take over databases and roles and rewrite the platform's audit trail. Give CREATEDB and CREATEROLE to the account of ConnectionStrings:Administration and take every one of them from the owner's account (docs/DEPLOYMENT.md)")]
    private static partial void LogPowerfulAccount(ILogger logger);

    /// <summary>
    /// Logs that the requests run as the master's owner (no application role of its own): the platform's audit trail is
    /// then only as safe as the owner's account.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The master database has no application role of its own ({Reason}): the requests run as its owner, which may delete the platform's audit trail past its trigger. Give ConnectionStrings:Database a password and leave Database:SeparateRole on (docs/DEPLOYMENT.md)")]
    private static partial void LogSharedRole(ILogger logger, string reason);

    /// <summary>
    /// Logs that the master's encoding or locale does not fold Ukrainian letters.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="database">The master database.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The master database {Database} is not in UTF8 or its locale (LC_CTYPE) does not fold Ukrainian letters: names, codes and addresses compare case-sensitively in Cyrillic and their unique indexes admit «ІТ» beside «іт». Create the cluster with a UTF-8 locale (initdb --locale-provider=icu --icu-locale=uk-UA, docs/DEPLOYMENT.md)")]
    private static partial void LogLocaleFoldsNothing(ILogger logger, string database);

    /// <summary>
    /// Logs that a cabinet outside Development holds demo accounts people can sign in with.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many active demo accounts have a password.</param>
    /// <param name="domain">The domain of the demo addresses.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} active account(s) at {Domain} have a password: they are demo accounts, which share one password that is no secret, so whoever knows it signs in as any of them that has no authenticator yet and guesses only the second factor of the others. A cabinet people really use must not have them: block them on their cards or erase the databases before the first real document (tools/DemoData/README.md)")]
    private static partial void LogDemoAccounts(ILogger logger, int count, string domain);

    /// <summary>
    /// Logs that nothing makes backups by itself.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Scheduled backups are off (Organizations:Backups:Schedule:Enabled): no copy of the platform or of any organization is made unless an operator or a timer of the server runs the commands backup --all and backup platform. Turn the schedule on and keep Organizations:BackupRoot on another machine (docs/DEPLOYMENT.md)")]
    private static partial void LogNoScheduledBackups(ILogger logger);

    /// <summary>
    /// Logs that uploads are not scanned for malware.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The malware scan is off (Storage:Antivirus:Host is empty): files people upload are stored and handed to others unscanned. Name the host of a ClamAV daemon there (docs/DEPLOYMENT.md)")]
    private static partial void LogNoMalwareScan(ILogger logger);

    /// <summary>
    /// Logs that the clocks of the application and of the PostgreSQL server differ.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="seconds">By how many seconds.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The clocks of this server and of the PostgreSQL server differ by {Seconds} s: the times of signatures, the life of tokens, the deadlines and the audit trail depend on synchronized clocks. Synchronize both with NTP (chrony or systemd-timesyncd, docs/DEPLOYMENT.md)")]
    private static partial void LogClocksDiffer(ILogger logger, long seconds);

    /// <summary>
    /// Logs that the clocks could not be compared (the start goes on).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The clocks of this server and of the PostgreSQL server could not be compared; the start goes on")]
    private static partial void LogClocksNotCompared(ILogger logger, Exception exception);

    /// <summary>
    /// Logs settings of the PostgreSQL server that endanger the data.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="settings">The settings that are off.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The PostgreSQL server runs with {Settings} off: a power cut may damage the databases (fsync, full_page_writes), or they bloat until the transaction identifiers run out (autovacuum, track_counts). Turn them on in postgresql.conf (docs/DEPLOYMENT.md)")]
    private static partial void LogUnsafeSettings(ILogger logger, string settings);

    /// <summary>
    /// Logs that the statistics of the restored master database were not gathered.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The restored master database was not analyzed: its queries may be slow until autovacuum gathers the statistics (or run ANALYZE there as its owner)")]
    private static partial void LogNotAnalyzed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a PostgreSQL server without the known security fixes.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="problem">What is wrong.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Problem}")]
    private static partial void LogOutdatedServer(ILogger logger, string problem);

    /// <summary>
    /// Logs that the collation of databases changed since they were created.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="databases">The databases.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The collation of the databases {Databases} changed since they were created (an upgrade of the operating system's C library or of ICU): their text indexes may be out of order. Rebuild them (REINDEX DATABASE) and then run ALTER DATABASE … REFRESH COLLATION VERSION in each (docs/DEPLOYMENT.md)")]
    private static partial void LogCollationChanged(ILogger logger, string databases);

    /// <summary>
    /// Logs that the pools of every server may need more connections than the PostgreSQL server admits.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="needed">The connections the pools may hold at once.</param>
    /// <param name="available">The connections the server admits for ordinary accounts.</param>
    /// <param name="organizations">The organizations' databases counted.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The cabinet may need {Needed} connections of the PostgreSQL server (the pools of every server and their work outside the pools, one operator command and a start), which admits {Available} (max_connections less the reserved ones) for {Organizations} organizations: under load new connections would be refused. Lower Database:MaxPoolSize or Organizations:MaxPoolSize, or raise max_connections (docs/DEPLOYMENT.md)")]
    private static partial void LogConnectionBudget(ILogger logger, int needed, int available, int organizations);

    /// <summary>
    /// Logs that organizations' databases have no roles of their own (review R2-X03).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">Why (<see cref="OrganizationOptions.SharedRolesReason"/>).</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Organizations' databases have no PostgreSQL roles of their own ({Reason}): their requests and migrations run as the master database's owner (ConnectionStrings:Database), so a compromised request path of one organization reaches every organization's database, the master's tables and the platform's audit trail. Leave Organizations:SeparateRoles on; an organization created without roles keeps running as the owner (docs/ORGANIZATION-DATABASES.md)")]
    private static partial void LogSharedOrganizationRoles(ILogger logger, string reason);

    /// <summary>
    /// Logs that several servers do not say their backup folder is shared (review R5-V04).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="processes">The processes of the cabinet.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Processes} processes of the cabinet (Organizations:Processes, else Organizations:Servers) and Organizations:BackupRootShared is not set: the backups and the operator's audit archives must live on storage every process shares, or deleting an organization leaves the archives another process wrote encrypted with a key that is gone. Mount one shared Organizations:BackupRoot in every process and set Organizations:BackupRootShared=true (docs/DEPLOYMENT.md)")]
    private static partial void LogBackupRootNotShared(ILogger logger, int processes);

    /// <summary>
    /// Logs that the first administrator was created and where it is activated (not the address: logs keep no e-mail
    /// addresses).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="activationUrl">The address of the activation page.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Created the first administrator (Seed:AdminEmail). Activate the account at {ActivationUrl}: a one-time code goes to that e-mail")]
    private static partial void LogAdministratorCreated(ILogger logger, string activationUrl);

    /// <summary>
    /// Logs that the root unit of an organization was missing and was created again.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The database of the organization {Code} had no root unit; created it again")]
    private static partial void LogRootRestored(ILogger logger, string code);

    /// <summary>
    /// Logs that an organization could not be prepared (it stays unavailable until a later attempt succeeds).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The database of the organization {Code} could not be prepared; the organization is unavailable and is tried again in the background")]
    private static partial void LogPrepareFailed(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Logs that an interrupted creation is finished.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Finishing the interrupted creation of the organization {Code}")]
    private static partial void LogCreationFinished(ILogger logger, string code);

    /// <summary>
    /// Logs that the start finished an interrupted deletion (review R4-V07: only once it did).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Finished the interrupted deletion of the organization {Code}")]
    private static partial void LogDeletionFinished(ILogger logger, string code);

    /// <summary>
    /// Logs that the start left an interrupted deletion to whoever holds one of its locks: another server, or the
    /// operator's archiving of its trail (review R4-V07).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The interrupted deletion of the organization {Code} is not finished by this start: another server works on it, or the operator archives its audit trail; the background work finishes it")]
    private static partial void LogDeletionLeft(ILogger logger, string code);

    /// <summary>
    /// Logs that the start waits for another operation on an organization (review R5-08).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="seconds">How long it waits at most (Organizations:StartLockWaitSeconds).</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The start waits up to {Seconds} s for another operation on the organization {Code} (a backup, a restore, a rotation of its passwords, a suspension, a resumption or a deletion) to finish")]
    private static partial void LogWaitingForLifecycle(ILogger logger, string code, int seconds);

    /// <summary>
    /// Logs that an organization's preparation was put off (review R4-Y04): another operation held its lifecycle lock.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="seconds">How long the start waited.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Another operation on the organization {Code} (a backup, a restore, a deletion…) held its lifecycle lock for more than {Seconds} s (Organizations:StartLockWaitSeconds): its preparation is put off and it is unavailable (503 organization_unavailable) until the lock is free; the background work prepares it then, within 30 s")]
    private static partial void LogPreparationDeferred(ILogger logger, string code, int seconds);

    /// <summary>
    /// Logs that the master holds again the data of accounts the record outside it names as erased (review R5-D02).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many accounts.</param>
    /// <param name="accounts">Their identifiers (the first of them), never an address.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The master database holds the data of {Count} account(s) that the record of the erased accounts (Organizations:BackupRoot/audit/erasures.jsonl) names as erased: {Accounts}. The databases are older than the record — restored to an earlier moment —, so whatever was erased, deleted or cancelled since is not in them: erase these accounts again (anonymize-account), and check the organizations whose deletion was decided or cancelled since, before people work in the cabinet (docs/INCIDENT-RESPONSE.md)")]
    private static partial void LogErasuresReturned(ILogger logger, int count, string accounts);

    /// <summary>
    /// Logs a seeding step that failed (the start goes on).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="step">The step.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Seeding step {Step} failed; the cabinet starts without it and the next start tries again")]
    private static partial void LogStepFailed(ILogger logger, string step, Exception exception);

    /// <summary>
    /// Logs memberships brought in line with an organization's positions.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="added">The memberships added.</param>
    /// <param name="removed">The memberships removed.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Memberships of organization {Code} did not match its positions: {Added} added, {Removed} removed")]
    private static partial void LogMembershipsRepaired(ILogger logger, string code, int added, int removed);

    /// <summary>
    /// Logs the participations of an organization that nothing was left of, and the admissions without grounds.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="removed">How many participations were removed.</param>
    /// <param name="withdrawn">How many admissions were taken away.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Participations of organization {Code} settled: {Removed} removed, {Withdrawn} admissions taken away")]
    private static partial void LogParticipationsSettled(ILogger logger, string code, int removed, int withdrawn);

    /// <summary>
    /// Logs that demo data was created.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number of demo accounts.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Created {Count} demo accounts")]
    private static partial void LogDemoCreated(ILogger logger, int count);

    /// <summary>
    /// Confirms that the account serving the requests holds no power (the application role: it stops the start, review
    /// R5-Q05) and warns when the master's owner holds powers only the administration of the organizations' databases
    /// needs (review M16) or when the requests of the master or of organizations' databases run as the owner (review
    /// R2-X03: <c>Organizations:SeparateRoles=false</c>, or organizations created so). In every environment alike: a developer's cabinet runs
    /// with the accounts of production (docs/DEVELOPMENT.md), so a deviation shows there first.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when checked.</returns>
    private async Task ReportPowersAsync(CancellationToken cancellationToken)
    {
        const string Powers = "SELECT rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls AS \"Value\" FROM pg_roles WHERE rolname = current_user";
        if (master.SeparateRole && await db.Database.SqlQueryRaw<bool>(Powers).SingleAsync(cancellationToken))
        {
            throw new InvalidOperationException($"The master database's application role {master.ApplicationRole} holds SUPERUSER, CREATEDB, CREATEROLE, REPLICATION or BYPASSRLS: a superuser has to remove them.");
        }

        if (master.SharedReason is { } reason)
        {
            LogSharedRole(logger, reason);
        }

        var withoutRoles = await db.Organizations.CountAsync(static o => o.OwnerPassword == null && o.State != OrganizationState.Deleting, cancellationToken);
        if (organizationOptions.Value.SharedRolesReason(withoutRoles) is { } shared)
        {
            LogSharedOrganizationRoles(logger, shared);
        }

        await using var owner = master.OwnerContext(TimeSpan.FromSeconds(30));
        if (await owner.Database.SqlQueryRaw<bool>(Powers).SingleAsync(cancellationToken))
        {
            LogPowerfulAccount(logger);
        }
    }

    /// <summary>
    /// Warns when the pools of every server (the master's, the log's, every organization's), their work outside the pools
    /// (the locks and connections of a creation and a deletion), one operator command and a start may need more than the
    /// PostgreSQL server admits for ordinary accounts (reviews R5-Q02, R5-V09): the formula of
    /// <see cref="DatabaseOptions.ConnectionsOfAllServers"/>, documented in docs/DEPLOYMENT.md.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when checked.</returns>
    private async Task ReportConnectionBudgetAsync(CancellationToken cancellationToken)
    {
        var available = await db.Database
            .SqlQueryRaw<int>("SELECT current_setting('max_connections')::int - current_setting('superuser_reserved_connections')::int - coalesce(nullif(current_setting('reserved_connections', true), '')::int, 0) AS \"Value\"")
            .SingleAsync(cancellationToken);
        var organizations = await db.Organizations.CountAsync(static o => o.State != OrganizationState.Deleting, cancellationToken);
        var logsHere = DatabaseOptions.LogTableOnTheMasterServer(master.OwnerConnectionString, configuration);
        var needed = databaseOptions.Value.ConnectionsOfAllServers(organizations, organizationOptions.Value, logsHere);
        if (needed > available)
        {
            LogConnectionBudget(logger, needed, available, organizations);
        }
    }

    /// <summary>
    /// Warns when the PostgreSQL server lacks the known security fixes (audit finding DB-03; <see cref="PostgresReleases"/>):
    /// the readiness is degraded until it is updated.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when checked.</returns>
    private async Task ReportServerVersionAsync(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(master.OwnerConnectionString);
        await connection.OpenAsync(cancellationToken);
        if (PostgresReleases.WarningOf("PostgreSQL server", connection.PostgreSqlVersion, databaseOptions.Value.MinimumServerVersion) is { } problem)
        {
            LogOutdatedServer(logger, problem);
        }
    }

    /// <summary>
    /// Warns when the master's encoding or locale cannot fold Ukrainian letters (every database of the cabinet copies
    /// them: <c>citext</c> compares names, codes and addresses through <c>lower()</c>, so under <c>LC_CTYPE=C</c>
    /// «ІТ-відділ» and «іт-відділ» would both pass a unique index), and when a database's collation changed under it
    /// (an upgrade of glibc or ICU: its text indexes may be out of order until rebuilt; docs/DEPLOYMENT.md).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when checked.</returns>
    private async Task ReportLocaleAsync(CancellationToken cancellationToken)
    {
        var folds = await db.Database
            .SqlQueryRaw<bool>("SELECT pg_encoding_to_char(encoding) = 'UTF8' AND lower('ЇҐЄІ') = 'їґєі' AS \"Value\" FROM pg_database WHERE datname = current_database()")
            .SingleAsync(cancellationToken);
        if (!folds)
        {
            LogLocaleFoldsNothing(logger, master.DatabaseName);
        }

        var changed = await db.Database
            .SqlQueryRaw<string?>("""
                SELECT string_agg(datname, ', ' ORDER BY datname) AS "Value" FROM pg_database
                WHERE (datname = current_database() OR starts_with(datname, current_database() || '_org_'))
                  AND datcollversion IS DISTINCT FROM pg_database_collation_actual_version(oid)
                """)
            .SingleAsync(cancellationToken);
        if (changed is not null)
        {
            LogCollationChanged(logger, changed);
        }
    }

    /// <summary>
    /// Warns when the PostgreSQL server runs with a protection of the data turned off: without <c>fsync</c> or
    /// <c>full_page_writes</c> a power cut may leave a database that cannot be read, without <c>autovacuum</c> (or
    /// <c>track_counts</c>, which it needs) the queues bloat and the transaction identifiers run out.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when checked.</returns>
    private async Task ReportUnsafeSettingsAsync(CancellationToken cancellationToken)
    {
        var off = await db.Database
            .SqlQueryRaw<string?>("""
                SELECT string_agg(name, ', ' ORDER BY name) AS "Value" FROM pg_settings
                WHERE name IN ('autovacuum', 'fsync', 'full_page_writes', 'track_counts') AND setting = 'off'
                """)
            .SingleAsync(cancellationToken);
        if (off is not null)
        {
            LogUnsafeSettings(logger, off);
        }
    }

    /// <summary>
    /// Warns, outside Development, of demo accounts people can sign in with (security test of 2026-12-28, S11-04): the
    /// start refuses <c>Seed:DemoData</c> there, but a cabinet filled for a trial keeps its accounts, and nothing else
    /// tells that a trial became the real cabinet.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when checked.</returns>
    private async Task ReportDemoAccountsAsync(CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment())
        {
            return;
        }

        var pattern = "%" + DemoPopulation.Domain;
        var count = await db.Users.CountAsync(u => u.IsActive && u.PasswordHash != null && EF.Functions.Like(u.Email!, pattern), cancellationToken);
        if (count > 0)
        {
            LogDemoAccounts(logger, count, DemoPopulation.Domain);
        }
    }

    /// <summary>
    /// Warns, outside Development, that the cabinet makes no backups by itself or scans no uploads (security review of
    /// 2026-12-28, R1, R9): both are off until the operator sets them, and a trial legitimately runs so, but nothing else
    /// tells that a trial became the real cabinet.
    /// </summary>
    private void ReportMissingProtections()
    {
        if (environment.IsDevelopment())
        {
            return;
        }

        if (MissingProtections.WarnsOfBackups(backupOptions.Value.Schedule.Enabled, processRole))
        {
            LogNoScheduledBackups(logger);
        }

        if (MissingProtections.WarnsOfScan(antivirusOptions.Value.IsConfigured, processRole))
        {
            LogNoMalwareScan(logger);
        }
    }

    /// <summary>
    /// Warns, outside Development, when the clocks of the application and of the PostgreSQL server differ by more than
    /// <see cref="ClockTolerance"/> (security review of 2026-12-28, R8). The server's moment is compared with the middle of
    /// the round trip that asked for it; a comparison that fails is logged and stops nothing.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when checked.</returns>
    private async Task ReportClocksAsync(CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment())
        {
            return;
        }

        try
        {
            var asked = timeProvider.GetUtcNow();
            var there = await db.Database.SqlQueryRaw<DateTimeOffset>("SELECT now() AS \"Value\"").SingleAsync(cancellationToken);
            var answered = timeProvider.GetUtcNow();
            var difference = (there - (asked + ((answered - asked) / 2))).Duration();
            if (difference > ClockTolerance)
            {
                var seconds = (long)Math.Round(difference.TotalSeconds);
                LogClocksDiffer(logger, seconds);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogClocksNotCompared(logger, exception);
        }
    }

    /// <summary>
    /// Warns when several servers do not say that their backup folder is shared (review R5-V04): the deletion of an
    /// organization gives the operator's archives of its trail to the platform only where it runs.
    /// </summary>
    private void ReportBackupRoot()
    {
        if (organizationOptions.Value.IsBackupRootUnshared())
        {
            var processes = organizationOptions.Value.ProcessCount();
            LogBackupRootNotShared(logger, processes);
        }
    }

    /// <summary>
    /// Runs a seeding step that must not stop the start: a failure is logged.
    /// </summary>
    /// <param name="step">The step's name for the log.</param>
    /// <param name="work">The step.</param>
    /// <returns>A task.</returns>
    private async Task TryInitializeAsync(string step, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStepFailed(logger, step, exception);
        }
    }

    /// <summary>
    /// Creates missing predefined roles; keeps administrator-made changes of existing ones.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles by code.</returns>
    private async Task<Dictionary<string, Role>> SeedRolesAsync(CancellationToken cancellationToken)
    {
        var existing = await db.Roles.Include(static r => r.Permissions).ToDictionaryAsync(static r => r.Code, cancellationToken);
        foreach (var definition in SystemRoles.All)
        {
            if (!existing.TryGetValue(definition.Code, out var role))
            {
                // A role an administrator made may already have the name of a predefined role a later release brings:
                // names are unique, so the new one takes its code as well (review I8.3).
                var name = Role.FreeName(definition.SourceName, definition.Code, existing.Values);
                role = new Role(definition.Code, name, definition.SourceDescription, isSystem: true);
                role.Update(name, definition.SourceDescription, definition.IsLeadership);
                role.SetPermissions(definition.Permissions);
                db.Roles.Add(role);
                existing[definition.Code] = role;
            }
            else if (role.IsAdministrator)
            {
                // New permissions added in later releases are always granted to administrators.
                role.SetPermissions(Permissions.Codes);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return existing;
    }

    /// <summary>
    /// Fills an empty unit type catalog with types common to most organizations; later changes of the administrator are kept.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The types by code.</returns>
    private async Task<Dictionary<string, UnitType>> SeedUnitTypesAsync(CancellationToken cancellationToken)
    {
        var existing = await db.UnitTypes.ToDictionaryAsync(static t => t.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
        if (existing.Count > 0)
        {
            return existing;
        }

        var order = 0;
        foreach (var (code, name, isOrganization, icon, description) in DefaultUnitTypes)
        {
            var type = new UnitType(code, name, isOrganization);
            order += 10;
            type.Update(code, name, description, icon, isOrganization, order);
            db.UnitTypes.Add(type);
            existing[code] = type;
        }

        await db.SaveChangesAsync(cancellationToken);
        return existing;
    }

    /// <summary>
    /// Creates the first organization (with its database) when the registry is empty and returns the oldest one.
    /// </summary>
    /// <param name="types">The unit types by code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first organization.</returns>
    private async Task<Organization> SeedRootAsync(Dictionary<string, UnitType> types, CancellationToken cancellationToken)
    {
        if (await registry.GetAllAsync(cancellationToken) is { Count: > 0 } existing)
        {
            return existing[0];
        }

        var type = await GetOrganizationTypeAsync(types, cancellationToken);
        var settings = options.Value;
        return await CreateOrganizationAsync(settings.OrganizationCode, settings.OrganizationName, settings.OrganizationShortName, type.Id, 0, cancellationToken);
    }

    /// <summary>
    /// Returns the first unit type of organizations, creating one when the catalog has none.
    /// </summary>
    /// <param name="types">The unit types by code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit type of an organization's root.</returns>
    private async Task<UnitType> GetOrganizationTypeAsync(Dictionary<string, UnitType> types, CancellationToken cancellationToken)
    {
        if (types.Values.Where(static t => t.IsOrganization).MinBy(static t => t.SortOrder) is { } type)
        {
            return type;
        }

        type = new UnitType("ORGANIZATION", "Організація", isOrganization: true);
        db.UnitTypes.Add(type);
        types[type.Code] = type;
        await db.SaveChangesAsync(cancellationToken);
        return type;
    }

    /// <summary>
    /// Creates an organization with its database and returns it.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The name.</param>
    /// <param name="shortName">The abbreviation.</param>
    /// <param name="typeId">The unit type of the root.</param>
    /// <param name="sortOrder">The display order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization.</returns>
    private async Task<Organization> CreateOrganizationAsync(string code, string name, string? shortName, Guid typeId, int sortOrder, CancellationToken cancellationToken)
    {
        var created = await provisioning.CreateNowAsync(code, name, shortName, typeId, sortOrder, cancellationToken);
        if (!created.IsSuccess)
        {
            throw new InvalidOperationException($"Cannot create the organization {code}: {created.Error.Message}");
        }

        registry.Invalidate();
        return await registry.FindAsync(created.Value, cancellationToken)
            ?? throw new InvalidOperationException($"The organization {code} is not in the registry.");
    }

    /// <summary>
    /// Creates or repairs the master's application role and sets its privileges.
    /// </summary>
    /// <param name="onlyAdd">Whether nothing is taken away from the role (an operator's command:
    /// <see cref="OrganizationDatabaseAdmin.GrantMasterAsync(MasterDatabase, bool, CancellationToken)"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task PrepareMasterRoleAsync(bool onlyAdd, CancellationToken cancellationToken)
    {
        var limit = databaseOptions.Value.ApplicationConnectionLimit(organizationOptions.Value.ProcessCount(), organizationOptions.Value.MigrationParallelism);
        var logs = configuration.GetConnectionString("Logs");

        // The cabinet's own accounts are let into the master before the administration account opens it, everybody else is
        // shut out once the application role is (audit DB-05). An operator's command only adds, like everywhere here.
        await admin.AdmitToMasterAsync(master, logs, cancellationToken);
        await admin.EnsureMasterRoleAsync(master, limit, onlyAdd, cancellationToken);
        await admin.GrantMasterAsync(master, onlyAdd, cancellationToken);
        if (!onlyAdd && await admin.CloseMasterAsync(master, logs, cancellationToken) is { } remedy)
        {
            LogMasterOpen(logger, master.DatabaseName, remedy);
        }
    }

    /// <summary>
    /// Takes the start's lock in the master database (<see cref="MasterLocks.Start"/>: waiting while another start or an
    /// operator's repair of the master's role holds it), which stops on a PostgreSQL server older than 16 before it asks
    /// anything of it (reviews R5-N10, R5-A01: <see cref="ServerVersionRefusal"/>).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lock (disposing it releases it).</returns>
    /// <exception cref="InvalidOperationException">When the server is too old.</exception>
    private async Task<MasterLock> TakeStartLockAsync(CancellationToken cancellationToken)
        => (await MasterLocks.TakeAsync(master.OwnerConnectionString, MasterLocks.Start, wait: true, cancellationToken))!;

    /// <summary>
    /// The migrator of the organizations' databases: brings each to the latest migration as its owner (a few at a time),
    /// finishes an interrupted creation or deletion, repairs the roles and privileges, a missing root unit and the copies
    /// of the members' accounts, and records the schema version in the registry. A failure in one organization is logged
    /// and leaves that organization unavailable (503) without stopping the others.
    /// </summary>
    /// <param name="types">The unit types by code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the databases are ready.</returns>
    private async Task PrepareOrganizationsAsync(Dictionary<string, UnitType> types, CancellationToken cancellationToken)
    {
        var typeId = (await GetOrganizationTypeAsync(types, cancellationToken)).Id;
        var all = (await registry.GetAllAsync(cancellationToken)).Select(static (o, i) => (o.Id, o.Code, Order: i)).ToList();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, organizationOptions.Value.MigrationParallelism), CancellationToken = cancellationToken };
        var wait = TimeSpan.FromSeconds(organizationOptions.Value.StartLockWaitSeconds);
        await Parallel.ForEachAsync(all, parallel, async (item, token) =>
        {
            try
            {
                await PrepareAsync(item.Id, typeId, item.Order, wait, reportDeferral: true, recheck: false, token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                schema.Failed(item.Id);
                LogPrepareFailed(logger, item.Code, exception);
            }
        });
        registry.Invalidate();
    }

    /// <summary>
    /// Reads what a preparation outside the start needs, the registry as it is now. The other processes are not told:
    /// nothing changed yet, and two processes looking at a failed organization would wake each other for ever.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit type of a root to restore and every organization, oldest first.</returns>
    private async Task<(Guid TypeId, List<Organization> All)> ReadForPreparationAsync(CancellationToken cancellationToken)
    {
        var typeId = await db.UnitTypes.AsNoTracking().Where(static t => t.IsOrganization).OrderBy(static t => t.SortOrder).Select(static t => t.Id).FirstOrDefaultAsync(cancellationToken);
        registry.InvalidateHere();
        return (typeId, [.. await registry.GetAllAsync(cancellationToken)]);
    }

    /// <summary>
    /// Has the registry read again after preparations in the background, here and in the other processes, which look at
    /// their own marks again then.
    /// </summary>
    /// <param name="prepared">How many organizations were prepared.</param>
    private void AnnouncePrepared(int prepared)
    {
        if (prepared > 0)
        {
            registry.Invalidate();
        }
        else
        {
            registry.InvalidateHere();
        }
    }

    /// <summary>
    /// Whether an organization's database serves as it is: the registry names the latest schema and no rotation of its
    /// passwords is under way, and its application role signs in, finds exactly the migrations of this version and the
    /// root unit. The pools of this process go first — they hold connections to a database a restore may have replaced —,
    /// and the types are read again, since the extension types of a restored database have other identifiers.
    /// </summary>
    /// <param name="organization">The organization, active, under its lifecycle lock.</param>
    /// <param name="databases">The organizations' databases.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether nothing has to be prepared.</returns>
    private async Task<bool> ServesAsync(Organization organization, OrganizationDatabases databases, CancellationToken cancellationToken)
    {
        if (!string.Equals(organization.SchemaVersion, schema.Latest, StringComparison.Ordinal)
            || organization.PendingOwnerPassword is not null
            || organization.PendingAppPassword is not null)
        {
            return false;
        }

        try
        {
            databases.ClearPoolsOf(organization);
            await using (var connection = new NpgsqlConnection(databases.ConnectionStringOf(organization)))
            {
                await connection.OpenAsync(cancellationToken);
                await connection.ReloadTypesAsync(cancellationToken);
            }

            return await scopes.RunAsync(organization, async services =>
            {
                var target = services.GetRequiredService<OrganizationDbContext>();
                var applied = await target.Database.GetAppliedMigrationsAsync(cancellationToken);
                return applied.SequenceEqual(target.Database.GetMigrations(), StringComparer.Ordinal)
                    && await target.OrganizationUnits.AnyAsync(u => u.Id == organization.Id, cancellationToken);
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The whole preparation repairs it, or fails with the reason.
            LogCheckFailed(logger, organization.Code, exception);
            return false;
        }
    }

    /// <summary>
    /// Prepares one organization in a scope of its own (the work runs in parallel).
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="typeId">The unit type of a root to restore.</param>
    /// <param name="order">The display order of a root to restore.</param>
    /// <param name="wait">How long to wait for the organization's lifecycle lock another operation holds.</param>
    /// <param name="reportDeferral">Whether a preparation put off is logged (the start; the background work's later
    /// attempts stay quiet).</param>
    /// <param name="recheck">Whether the organization was marked failed here and may have been repaired since: one that
    /// serves is only checked, and one that is being created, suspended or deleted is left alone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the preparation was put off (another operation held the lock all the
    /// while: the organization stays unavailable, <see cref="OrganizationSchema.Deferred"/>), else <see langword="true"/>.</returns>
    private async Task<bool> PrepareAsync(Guid id, Guid typeId, int order, TimeSpan wait, bool reportDeferral, bool recheck, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var registered = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<OrganizationProvisioning>();
        var databases = scope.ServiceProvider.GetRequiredService<OrganizationDatabaseAdmin>();
        if (await registered.Organizations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) is not { } organization)
        {
            // Gone meanwhile (a deferred one the background work tries again).
            schema.Prepared(id);
            return true;
        }

        if (recheck && !organization.IsActive)
        {
            return true;
        }

        switch (organization.State)
        {
            case OrganizationState.Deleting when organization.DeleteAfter > timeProvider.GetUtcNow():
                // Decided, not due yet (audit DB-01): everything stays as it is until then.
                return true;
            case OrganizationState.Deleting:
                // Under the lock of that organization, like the background work (which may hold it on another server): what
                // another holder works on is theirs, and nothing is reported as finished (review R4-V07).
                if (await lifecycle.FinishDeletionAsync(id, wait: false, cancellationToken))
                {
                    LogDeletionFinished(logger, organization.Code);
                }
                else
                {
                    LogDeletionLeft(logger, organization.Code);
                }

                return true;
            case OrganizationState.Creating:
                // Finished as the background work does it, in a scope of its own and under the lock of that
                // organization (another server's background work may hold it), with the administrator's choice of the
                // root unit (review I8.1); a failure removes what it created.
                LogCreationFinished(logger, organization.Code);
                await using (var creation = scopeFactory.CreateAsyncScope())
                {
                    await creation.ServiceProvider.GetRequiredService<OrganizationProvisioning>().FinishCreationAsync(id, cancellationToken);
                }

                return true;
        }

        // Under the lifecycle lock of the organization (review R5-08, R4-X03): a backup, a restore, a rotation of the
        // passwords, a suspension, a resumption or a deletion under way — a request or an operator's command, on any
        // server — finishes before the start settles a rotation, repairs the roles or migrates the database, and the
        // organization is read again after it. The start waits for it at most Organizations:StartLockWaitSeconds (review
        // R4-Y04): an operator's backup of an hour no longer holds the whole cabinet back; the organization is left out,
        // unavailable, and the background work prepares it once the lock is free.
        await using var held = await HoldLifecycleAsync(organization, registered, wait, cancellationToken);
        if (held is null)
        {
            schema.Deferred(id);
            if (reportDeferral)
            {
                // Said once, by the start: the background work's later attempts (no wait) stay quiet until one succeeds.
                LogPreparationDeferred(logger, organization.Code, (int)wait.TotalSeconds);
            }

            return false;
        }

        await registered.Entry(organization).ReloadAsync(cancellationToken);
        if (registered.Entry(organization).State == EntityState.Detached || organization.State is not (OrganizationState.Active or OrganizationState.Suspended))
        {
            // Deleted or being deleted meanwhile: the deletion (or the next start) finishes it.
            schema.Prepared(id);
            return true;
        }

        if (recheck && !organization.IsActive)
        {
            // Suspended while the lock was waited for: its resumption prepares it.
            return true;
        }

        // A restore the process did not finish (review R5-N08: a signal or a crash between the marker and the end of the
        // replacement) is finished first; one that cannot be finished fails the preparation with the reason, and the
        // organization stays unavailable.
        await scope.ServiceProvider.GetRequiredService<OrganizationBackups>().SettleInterruptedRestoreAsync(organization, held, cancellationToken);

        if (recheck)
        {
            // Read before anything is said to work: a lost key keeps the organization unavailable.
            scope.ServiceProvider.GetRequiredService<FileKeys>().Of(organization);
            if (await ServesAsync(organization, scope.ServiceProvider.GetRequiredService<OrganizationDatabases>(), cancellationToken))
            {
                schema.Prepared(id);
                return true;
            }
        }

        // A rotation of the passwords that was interrupted, then the roles and the privileges (a suspended database stays
        // locked). A missing database is not created again empty: the organization stays unavailable until it is
        // restored.
        await lifecycle.SettlePasswordChangeAsync(organization, cancellationToken);
        await databases.RepairAsync(organization, cancellationToken);
        if (organization.State == OrganizationState.Suspended)
        {
            await databases.LockAsync(organization, cancellationToken);
        }

        // Its key of the files must be there and readable: a lost one is never replaced (audit DB-01) — a new key would
        // leave every file and backup of the organization unreadable without a word —, the organization stays unavailable.
        scope.ServiceProvider.GetRequiredService<FileKeys>().Of(organization);

        var version = await databases.MigrateAsync(organization, cancellationToken);
        if (version != organization.SchemaVersion)
        {
            organization.Migrated(version, timeProvider.GetUtcNow());
        }

        await registered.SaveChangesAsync(cancellationToken);
        if (recheck)
        {
            // The database may be another one than this process opened before (ServesAsync says why).
            var served = scope.ServiceProvider.GetRequiredService<OrganizationDatabases>();
            served.ClearPoolsOf(organization);
            await using var connection = new NpgsqlConnection(served.ConnectionStringOf(organization));
            await connection.OpenAsync(cancellationToken);
            await connection.ReloadTypesAsync(cancellationToken);
        }

        schema.Prepared(id);
        if (!organization.IsActive)
        {
            return true;
        }

        var (added, left) = await Departures.ReconcileAsync(scopes, scope.ServiceProvider.GetRequiredService<Memberships>(), organization, timeProvider, cancellationToken);
        if (added + left > 0)
        {
            LogMembershipsRepaired(logger, organization.Code, added, left);
        }

        var (gone, withdrawn) = await scope.ServiceProvider.GetRequiredService<Memberships>().SettleParticipationsAsync(
            id,
            people => scopes.RunAsync(organization, services => ParticipationEvidence.FindAsync(services, people, cancellationToken)),
            cancellationToken);
        if (gone + withdrawn > 0)
        {
            LogParticipationsSettled(logger, organization.Code, gone, withdrawn);
        }

        var people = await registered.Memberships.Where(m => m.OrganizationId == id).Select(static m => m.UserId)
            .Union(registered.Participations.Where(p => p.OrganizationId == id).Select(static p => p.UserId))
            .ToListAsync(cancellationToken);
        var profiles = (await registered.Users.AsNoTracking().Where(u => people.Contains(u.Id)).ToListAsync(cancellationToken)).Select(MemberProfile.Of).ToList();
        await scopes.RunAsync(organization, async services =>
        {
            var target = services.GetRequiredService<OrganizationDbContext>();

            // A database restored or created again by hand may miss the root unit; everything placed in the organization
            // needs it.
            if (!await target.OrganizationUnits.AnyAsync(u => u.Id == id, cancellationToken))
            {
                var rootType = organization.RootTypeId ?? typeId;
                var root = OrganizationUnit.Root(id, organization.Code, organization.Name, rootType);
                root.Update(organization.Code, organization.Name, organization.ShortName, rootType, organization.RootTypeId is null ? order : organization.RootSortOrder);
                target.OrganizationUnits.Add(root);
                await target.SaveChangesAsync(cancellationToken);
                LogRootRestored(logger, organization.Code);
            }

            await MemberSync.CopyAsync(target, profiles, cancellationToken);
        });
        return true;
    }

    /// <summary>
    /// Takes the lifecycle lock of an organization for its preparation, saying so when the start has to wait for another
    /// holder (a long backup), at most a while (review R4-Y04).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="master">The master database of the preparation's scope.</param>
    /// <param name="wait">How long to wait for another holder (<see cref="TimeSpan.Zero"/>: not at all).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lock, or <see langword="null"/> when another operation held it all the while.</returns>
    private async Task<MasterLock?> HoldLifecycleAsync(Organization organization, MasterDbContext master, TimeSpan wait, CancellationToken cancellationToken)
    {
        var connectionString = master.Database.GetConnectionString() ?? throw new InvalidOperationException("The master database has no connection string.");
        if (await MasterLocks.TakeAsync(connectionString, MasterLocks.LifecycleOf(organization.Id), wait: false, cancellationToken) is { } taken)
        {
            return taken;
        }

        if (wait <= TimeSpan.Zero)
        {
            return null;
        }

        LogWaitingForLifecycle(logger, organization.Code, (int)wait.TotalSeconds);
        return await MasterLocks.TakeAsync(connectionString, MasterLocks.LifecycleOf(organization.Id), wait, cancellationToken);
    }

    /// <summary>
    /// Creates the first administrator of a new cabinet: only while the master database holds no other account, so a
    /// cabinet whose administrators all left (or a changed <c>Seed:AdminEmail</c>) never gets an account handed to
    /// whoever controls that address; an interrupted first start finishes the placement.
    /// </summary>
    /// <param name="root">The first organization.</param>
    /// <param name="adminRole">The administrator role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the administrator exists.</returns>
    private async Task SeedAdministratorAsync(Organization root, Role adminRole, CancellationToken cancellationToken)
    {
        // The address as every account keeps it (review R4-Z03; the settings check refused anything else).
        var adminEmail = EmailAddress.Normalize(options.Value.AdminEmail)
            ?? throw new InvalidOperationException("Seed:AdminEmail is not an e-mail address.");
        var adminAddress = userManager.NormalizeEmail(adminEmail);
        if (await db.Users.AnyAsync(u => u.NormalizedEmail != adminAddress, cancellationToken))
        {
            return;
        }

        var exists = await scopes.RunAsync(root, services => services.GetRequiredService<OrganizationDbContext>().StaffPositions.AnyAsync(p => p.RoleId == adminRole.Id, cancellationToken));
        if (exists)
        {
            return;
        }

        var first = await userManager.FindByEmailAsync(adminEmail);
        if (first is null)
        {
            first = new User(adminEmail, "Адміністратор", "Системний", null);
            var result = await userManager.CreateAsync(first);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Cannot create the administrator: {string.Join(" ", result.Errors.Select(static e => e.Description))}");
            }

            // No password exists anywhere: the administrator activates the account by e-mail like every other user.
            LogAdministratorCreated(logger, emailOptions.Value.SiteUrl.TrimEnd('/') + AccountEmails.ActivationPath);
        }

        await AddPositionAsync(root, first, [(root.Id, adminRole.Id, "Системний адміністратор", true)], cancellationToken);
    }

    /// <summary>
    /// Gives a person positions in an organization and records the membership.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="user">The account.</param>
    /// <param name="positions">The positions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AddPositionAsync(Organization organization, User user, List<(Guid UnitId, Guid RoleId, string? Title, bool IsPrimary)> positions, CancellationToken cancellationToken)
    {
        await scopes.RunAsync(organization, async services =>
        {
            var target = services.GetRequiredService<OrganizationDbContext>();
            (await SeedMembers.GetTrackedAsync(target, user, cancellationToken)).SetPositions(positions);
            await target.SaveChangesAsync(cancellationToken);
        });
        await memberships.SyncAsync(organization.Id, [(user.Id, true)], cancellationToken);
    }

    /// <summary>
    /// Creates the demo organizations beside the first one (the charity fund; with the full volume a company too), each
    /// with its database.
    /// </summary>
    /// <param name="demoUnits">The demo units: an organization is one whose parent is empty.</param>
    /// <param name="types">The unit types by code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations by code; one whose unit type was removed is left out.</returns>
    private async Task<Dictionary<string, Organization>> SeedDemoOrganizationsAsync(IReadOnlyList<(string Code, string Name, string? Short, string Type, string? Parent)> demoUnits, Dictionary<string, UnitType> types, CancellationToken cancellationToken)
    {
        var organizations = new Dictionary<string, Organization>(StringComparer.OrdinalIgnoreCase);
        var order = 0;
        foreach (var (code, name, shortName, typeCode, parent) in demoUnits)
        {
            if (parent is not { Length: 0 })
            {
                continue;
            }

            order++;
            if (await registry.FindByCodeAsync(code, cancellationToken) is { } existing)
            {
                organizations[code] = existing;
            }
            else if (types.TryGetValue(typeCode, out var type))
            {
                organizations[code] = await CreateOrganizationAsync(code, name, shortName, type.Id, order, cancellationToken);
            }
        }

        return organizations;
    }

    /// <summary>
    /// Creates the demo structures: the units of the first organization and of the other demo organizations, each in
    /// its database.
    /// </summary>
    /// <param name="root">The first organization.</param>
    /// <param name="organizations">The other demo organizations by code.</param>
    /// <param name="demoUnits">The demo units, parents first.</param>
    /// <param name="types">The unit types by code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units by code with their organizations.</returns>
    private async Task<Dictionary<string, (Organization Organization, Guid UnitId)>> SeedDemoUnitsAsync(Organization root, Dictionary<string, Organization> organizations, IReadOnlyList<(string Code, string Name, string? Short, string Type, string? Parent)> demoUnits, Dictionary<string, UnitType> types, CancellationToken cancellationToken)
    {
        var placed = new Dictionary<string, (Organization Organization, Guid UnitId)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, organization) in organizations)
        {
            placed[code] = (organization, organization.Id);
        }

        // A unit belongs to the organization its parent does; one without a parent to the first organization. The
        // parents come first, so one pass finds them all; a unit of an organization that was not created has no owner.
        var owners = new Dictionary<string, Organization>(organizations, StringComparer.OrdinalIgnoreCase);
        foreach (var (code, _, _, _, parent) in demoUnits)
        {
            if (parent is null)
            {
                owners[code] = root;
            }
            else if (parent.Length > 0 && owners.TryGetValue(parent, out var owner))
            {
                owners[code] = owner;
            }
        }

        foreach (var organization in (Organization[])[root, .. organizations.Values])
        {
            await scopes.RunAsync(organization, async services =>
            {
                var target = services.GetRequiredService<OrganizationDbContext>();
                var units = await target.OrganizationUnits.ToDictionaryAsync(static u => u.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
                var order = 0;
                foreach (var (code, name, shortName, typeCode, parent) in demoUnits)
                {
                    if (parent is { Length: 0 } || !owners.TryGetValue(code, out var owner) || owner.Id != organization.Id)
                    {
                        continue;
                    }

                    if (!units.TryGetValue(code, out var unit))
                    {
                        // Demo units need the default types; those the administrator has removed are skipped.
                        if (!types.TryGetValue(typeCode, out var type))
                        {
                            continue;
                        }

                        var parentId = parent is null ? organization.Id : units.TryGetValue(parent, out var parentUnit) ? parentUnit.Id : organization.Id;
                        unit = new OrganizationUnit(code, name, type.Id, parentId);
                        unit.Update(code, name, shortName, type.Id, ++order);
                        target.OrganizationUnits.Add(unit);
                        units[code] = unit;
                    }

                    placed[code] = (organization, unit.Id);
                }

                await target.SaveChangesAsync(cancellationToken);
            });
        }

        return placed;
    }

    /// <summary>
    /// Creates demo staff accounts with a known password (they still enroll an authenticator at the first sign-in), each
    /// with positions in their organizations. One marked so gets no password and awaits activation, or is blocked.
    /// </summary>
    /// <param name="root">The first organization.</param>
    /// <param name="units">The units by code with their organizations.</param>
    /// <param name="roles">The roles by code.</param>
    /// <param name="staff">The demo people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the accounts exist.</returns>
    private async Task SeedDemoStaffAsync(Organization root, Dictionary<string, (Organization Organization, Guid UnitId)> units, Dictionary<string, Role> roles, IReadOnlyList<DemoPerson> staff, CancellationToken cancellationToken)
    {
        var password = options.Value.DemoPassword;
        if (string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var created = 0;
        foreach (var person in staff)
        {
            (Organization Organization, Guid UnitId) place = person.Unit is null ? (root, root.Id) : units.GetValueOrDefault(person.Unit);
            if (place.Organization is null || await userManager.FindByEmailAsync(person.Email) is not null)
            {
                continue;
            }

            // A demo account gets its password from the settings instead of the activation, which is what proves an
            // address: its made-up address counts as proven, so it can confirm its taxpayer number (review R2-Y01). One
            // that awaits activation has neither, like an account an administrator has just created.
            var user = new User(person.Email, person.Last, person.First, person.Middle) { EmailConfirmed = !person.AwaitsActivation };
            user.SetTaxNumber(person.TaxNumber);
            if (person.IsBlocked)
            {
                user.SetActive(false);
            }

            var result = person.AwaitsActivation ? await userManager.CreateAsync(user) : await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                continue;
            }

            // The main position first; another one in the same organization is a second position there (it shows how
            // one person can work in several units), one in another organization makes the person work in both.
            var positions = new Dictionary<Guid, (Organization Organization, List<(Guid UnitId, Guid RoleId, string? Title, bool IsPrimary)> Positions)>
            {
                [place.Organization.Id] = (place.Organization, [(place.UnitId, roles[person.Role].Id, person.Title, true)]),
            };
            foreach (var (unitCode, role, title) in person.Also)
            {
                if (!units.TryGetValue(unitCode, out var other))
                {
                    continue;
                }

                if (!positions.TryGetValue(other.Organization.Id, out var there))
                {
                    there = (other.Organization, []);
                    positions[other.Organization.Id] = there;
                }

                there.Positions.Add((other.UnitId, roles[role].Id, title, there.Positions.Count == 0));
            }

            foreach (var (organization, held) in positions.Values)
            {
                await AddPositionAsync(organization, user, held, cancellationToken);
            }

            created++;
        }

        if (created > 0)
        {
            LogDemoCreated(logger, created);
        }
    }
}
