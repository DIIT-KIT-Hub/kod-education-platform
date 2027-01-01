using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Testing.Databases;

/// <summary>
/// The PostgreSQL server of the tests and its pool of test databases. A slot is a pair — <c>odc_tests_&lt;n&gt;</c>
/// (master) and <c>odc_tests_&lt;n&gt;_org</c> (organizations) — lent to one test class at a time
/// (<see cref="PostgresDatabase"/>), so classes run in parallel on as many slots as run at once. The
/// slots are dropped when the run ends, and whatever a run that was cut off left goes with the last one to end
/// (<see cref="TestRun"/>). Only the build server, thrown away as a whole, keeps them for its next test project: a slot found
/// there is built again only when the models changed (the hash of their creation scripts is the comment of the master
/// database, written once both are complete). A run holds a session advisory lock per slot it uses, so two runs on one
/// server never share a slot. The server comes from <c>ODC_TEST_DATABASE</c> (a connection string; CI) or from the developer's user secrets
/// of ODC.Web (<see cref="FromUserSecrets"/>); only the database names are replaced, so the developer's data is never
/// touched.
/// </summary>
public sealed class PostgresServer : IAsyncLifetime
{
    /// <summary>
    /// The user-secrets id of ODC.Web.
    /// </summary>
    private const string WebSecretsId = "odc-web-3b8f9c52-6a41-4e0b-9d7e-2f5c1a7e8d10";

    /// <summary>
    /// The first key of the advisory locks of the slots (the second one is the slot's number).
    /// </summary>
    private const int LockSpace = 0x0D_C7E5;

    /// <summary>
    /// How many slots are dropped at once: a drop waits for a checkpoint, which drops made together share.
    /// </summary>
    private const int DropsAtOnce = 4;

    /// <summary>
    /// The slots this run holds that no class uses.
    /// </summary>
    private static readonly ConcurrentBag<Lease> Free = [];

    /// <summary>
    /// Every slot this run holds (dropped at its end).
    /// </summary>
    private static readonly ConcurrentQueue<Lease> Held = [];

    /// <summary>
    /// The hash of the creation scripts of both models, computed once.
    /// </summary>
    private static readonly Lazy<string> ModelHash = new(ComputeModelHash);

    /// <summary>
    /// The run of this test project, or null without a server and on the build server.
    /// </summary>
    private TestRun? _run;

    /// <summary>
    /// Gets the configured connection string of the server, or null when none is configured.
    /// </summary>
    public static string? Configured { get; } = Environment.GetEnvironmentVariable("ODC_TEST_DATABASE") is { Length: > 0 } variable
        ? variable
        : FromUserSecrets(new ConfigurationBuilder().AddUserSecrets(WebSecretsId).Build());

    /// <summary>
    /// The server of the developer's user secrets of ODC.Web: the account of <c>ConnectionStrings:Administration</c>
    /// when set — it has <c>CREATEDB</c> and <c>CREATEROLE</c>, like CI's account, while a master's owner set up as in
    /// production has neither (docs/DEPLOYMENT.md) —, else that of <c>ConnectionStrings:Database</c>.
    /// </summary>
    /// <param name="secrets">The user secrets.</param>
    /// <returns>The connection string, or null when neither is set.</returns>
    public static string? FromUserSecrets(IConfiguration secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        foreach (var name in (string[])["Administration", "Database"])
        {
            if (secrets.GetConnectionString(name) is { Length: > 0 } connectionString)
            {
                return connectionString;
            }
        }

        return null;
    }

    /// <summary>
    /// Lends a slot: a free one of this run, else the first slot no run holds (built when missing or outdated).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The slot, or null when no server is configured.</returns>
    public static async Task<Lease?> RentAsync(CancellationToken cancellationToken)
    {
        if (Configured is null)
        {
            return null;
        }

        if (Free.TryTake(out var free))
        {
            return free;
        }

        var lease = await Lease.TakeAsync(Configured, cancellationToken);
        Held.Enqueue(lease);
        return lease;
    }

    /// <summary>
    /// Takes a slot back for the next class.
    /// </summary>
    /// <param name="lease">The slot.</param>
    public static void Return(Lease lease) => Free.Add(lease);

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        if (Configured is not null && !Required.OnBuildServer)
        {
            _run = await TestRun.BeginAsync(Configured, TestContext.Current.CancellationToken);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // The pools of the test classes keep connections to the databases about to go.
        NpgsqlConnection.ClearAllPools();
        await Parallel.ForEachAsync(Held, new ParallelOptions { MaxDegreeOfParallelism = DropsAtOnce }, static (lease, _) => lease.DisposeAsync());
        Held.Clear();
        if (_run is not null)
        {
            await _run.DisposeAsync();
        }
    }

    /// <summary>
    /// Hashes the creation scripts of both models and the version of the way a slot is emptied: a slot built from other
    /// models, or emptied by other rules (before the seeded rows were kept), is built again.
    /// </summary>
    /// <returns>The hash in hexadecimal.</returns>
    private static string ComputeModelHash()
    {
        var connection = new NpgsqlConnectionStringBuilder(Configured) { Database = "odc_tests" }.ConnectionString;
        using var master = new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>().UseNpgsql(connection).UseSnakeCaseNamingConvention().Options);
        using var organization = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>().UseNpgsql(connection).UseSnakeCaseNamingConvention().Options);
        var scripts = master.Database.GenerateCreateScript() + organization.Database.GenerateCreateScript() + "\n-- reset: seeded rows kept";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(scripts)));
    }

    /// <summary>
    /// A slot of the pool held by this run: the master database, the organizations' database and the session that holds
    /// the slot's advisory lock.
    /// </summary>
    public sealed class Lease : IAsyncDisposable
    {
        /// <summary>
        /// Brings the document types and the registration journals back to the built-in ones as the model seeds them: unlike the other seeded tables, an
        /// organization adds rows of its own there and changes the seeded ones, their order too (the orders are those of
        /// <c>BuiltInDocumentTypes.All</c>). The braces of the template are put in by the
        /// server, since EF Core reads those of a statement as its parameters.
        /// </summary>
        private const string BuiltInTypesOnly =
            "UPDATE document_types SET numbered_at = 'OnCreation', journal_id = NULL WHERE numbered_at <> 'OnCreation' OR journal_id IS NOT NULL;"
            + "DELETE FROM registration_journals WHERE NOT is_built_in;"
            + "UPDATE registration_journals AS j SET is_active = TRUE, sort_order = v.sort_order, index_template = v.prefix || translate('(yyyy)/(n)', '()', chr(123) || chr(125)) "
            + "FROM (VALUES ('IN', 10, 'ВХ-'), ('OUT', 20, 'ВИХ-'), ('INT', 30, 'ВН-')) AS v (code, sort_order, prefix) WHERE j.code = v.code::citext;"
            + "DELETE FROM document_types WHERE NOT is_built_in;"
            + "UPDATE document_types SET description = NULL, is_active = TRUE, number_template = translate('(yyyy)/(n)', '()', chr(123) || chr(125)), has_own_numbers = FALSE, default_route_id = NULL, fields = '[]' "
            + "WHERE NOT is_active OR has_own_numbers OR description IS NOT NULL OR number_template <> translate('(yyyy)/(n)', '()', chr(123) || chr(125)) OR default_route_id IS NOT NULL OR fields <> '[]';"
            + "UPDATE document_types SET is_contract = (code = 'Contract') WHERE is_contract <> (code = 'Contract');"
            + "UPDATE document_types AS t SET sort_order = v.sort_order FROM (VALUES ('Order', 10), ('Directive', 20), ('Memo', 30), ('Application', 40), ('Report', 50), "
            + "('Minutes', 60), ('Contract', 70), ('Certificate', 80), ('Regulation', 90), ('Letter', 100), ('Act', 110), ('Other', 990)) AS v (code, sort_order) "
            + "WHERE t.code = v.code AND t.sort_order <> v.sort_order;";

        /// <summary>
        /// Takes the letterheads off the built-in document types: those rows stay, so a letterhead a test chose for one could
        /// not be deleted. A type a test made ask for signed resolutions stops asking, for the same reason.
        /// </summary>
        private const string NoLetterheads = "UPDATE document_types SET letterhead_id = NULL, letterhead_requisites = NULL WHERE letterhead_id IS NOT NULL;"
            + "UPDATE document_types SET requires_signed_resolutions = FALSE WHERE requires_signed_resolutions;";

        /// <summary>
        /// The session that holds the slot's lock (on the server's <c>postgres</c> database, outside every pool).
        /// </summary>
        private readonly NpgsqlConnection _lock;

        /// <summary>
        /// Initializes a new instance of the <see cref="Lease"/> class.
        /// </summary>
        /// <param name="configured">The connection string of the server.</param>
        /// <param name="name">The name of the master database.</param>
        /// <param name="lockSession">The session that holds the slot's lock.</param>
        private Lease(string configured, string name, NpgsqlConnection lockSession)
        {
            _lock = lockSession;

            // Classes run in parallel (one per processor) and a test may race dozens of requests (sign-in guards: 80): each
            // database's pool is capped, so the whole run stays under the server's max_connections (100 by default) and a
            // request waits for a free connection instead; on Windows the server starts a process per connection, one
            // after another, so opening one may take longer than the default 15 s. A connection left idle closes
            // within half a minute: kept for the default five minutes, the idle ones of every class added up to
            // max_connections and another class was refused (53300); much sooner, and the run spends its time opening them.
            MasterConnectionString = new NpgsqlConnectionStringBuilder(configured) { Database = name, Options = "-c synchronous_commit=off", Timeout = 60, MaxPoolSize = 25, ConnectionIdleLifetime = 20, ConnectionPruningInterval = 5 }.ConnectionString;
            OrganizationConnectionString = new NpgsqlConnectionStringBuilder(configured) { Database = name + "_org", Options = "-c synchronous_commit=off", Timeout = 60, MaxPoolSize = 25, ConnectionIdleLifetime = 20, ConnectionPruningInterval = 5 }.ConnectionString;
            MasterOptions = new DbContextOptionsBuilder<MasterDbContext>().UseNpgsql(MasterConnectionString).UseSnakeCaseNamingConvention().Options;
            OrganizationOptions = new DbContextOptionsBuilder<OrganizationDbContext>().UseNpgsql(OrganizationConnectionString).UseSnakeCaseNamingConvention().Options;
            using var master = new MasterDbContext(MasterOptions);
            MasterReset = DeleteAll(DependantsFirst(master.GetService<IDesignTimeModel>().Model));
            using var organization = new OrganizationDbContext(OrganizationOptions);
            OrganizationReset = NoLetterheads + DeleteAll(DependantsFirst(organization.GetService<IDesignTimeModel>().Model)) + BuiltInTypesOnly;
        }

        /// <summary>
        /// Gets the connection string of the master database.
        /// </summary>
        public string MasterConnectionString { get; }

        /// <summary>
        /// Gets the connection string of the organizations' database.
        /// </summary>
        public string OrganizationConnectionString { get; }

        /// <summary>
        /// Gets the options of a context on the master database.
        /// </summary>
        public DbContextOptions<MasterDbContext> MasterOptions { get; }

        /// <summary>
        /// Gets the options of a context on the organizations' database.
        /// </summary>
        public DbContextOptions<OrganizationDbContext> OrganizationOptions { get; }

        /// <summary>
        /// Gets the statement that empties every table of the master database (dependants first).
        /// </summary>
        public string MasterReset { get; }

        /// <summary>
        /// Gets the statement that empties every table of the organizations' database (dependants first).
        /// </summary>
        public string OrganizationReset { get; }

        /// <summary>
        /// Takes the first slot no session holds (the slots of this run are held by sessions of their own) and makes it
        /// ready.
        /// </summary>
        /// <param name="configured">The connection string of the server.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The slot.</returns>
        public static async Task<Lease> TakeAsync(string configured, CancellationToken cancellationToken)
        {
            // Outside the pool: closing the session must end it, which releases the lock.
            var session = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(configured) { Database = "postgres", Pooling = false }.ConnectionString);
            await session.OpenAsync(cancellationToken);
            try
            {
                for (var slot = 0; ; slot++)
                {
                    await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@space, @slot)", session);
                    command.Parameters.AddWithValue("space", LockSpace);
                    command.Parameters.AddWithValue("slot", slot);
                    if (await command.ExecuteScalarAsync(cancellationToken) is true)
                    {
                        var lease = new Lease(configured, $"odc_tests_{slot}", session);
                        await lease.PrepareAsync(cancellationToken);
                        return lease;
                    }
                }
            }
            catch
            {
                await session.DisposeAsync();
                throw;
            }
        }

        /// <summary>
        /// Drops the slot's databases, still under its lock (the build server keeps them for the next test project), and
        /// releases the lock.
        /// </summary>
        /// <returns>A task that completes when the session is closed.</returns>
        public async ValueTask DisposeAsync()
        {
            await using (_lock)
            {
                if (Required.OnBuildServer)
                {
                    return;
                }

                try
                {
                    foreach (var connection in new[] { OrganizationConnectionString, MasterConnectionString })
                    {
                        await TestDatabases.DropAsync(_lock, new NpgsqlConnectionStringBuilder(connection).Database!, CancellationToken.None);
                    }
                }
                catch (NpgsqlException)
                {
                    // Still in use, or the server went away: no reason to fail tests that passed. The last run to end
                    // tries again (TestRun).
                }
            }
        }

        /// <summary>
        /// Builds the statement that deletes every row of the tables, in their order. Deleting the few rows of a test is
        /// much faster than TRUNCATE (which rewrites every table); the names come from the models, never from input. The
        /// trail's append-only trigger a test installed (AuditArchiveTests) goes first, so a failed test leaves no slot that
        /// cannot be emptied.
        /// </summary>
        /// <param name="tables">The names.</param>
        /// <returns>The statement.</returns>
        private static string DeleteAll(List<string> tables) =>
            "DROP TRIGGER IF EXISTS audit_entries_append_only ON audit_entries;DROP TRIGGER IF EXISTS audit_entries_no_truncate ON audit_entries;"
            + "DROP TRIGGER IF EXISTS audit_links_append_only ON audit_links;DROP TRIGGER IF EXISTS audit_links_no_truncate ON audit_links;"
            + "DROP TRIGGER IF EXISTS audit_checkpoints_append_only ON audit_checkpoints;DROP TRIGGER IF EXISTS audit_checkpoints_no_truncate ON audit_checkpoints;"
            + "DROP TRIGGER IF EXISTS audit_links_next_number ON audit_links;DROP TRIGGER IF EXISTS audit_checkpoints_boundary ON audit_checkpoints;"
            + "DROP TRIGGER IF EXISTS audit_links_quarantine_append_only ON audit_links_quarantine;DROP TRIGGER IF EXISTS audit_links_quarantine_no_truncate ON audit_links_quarantine;"
            + string.Concat(tables.Select(static t => $"DELETE FROM \"{t}\";"));

        /// <summary>
        /// Orders the tables so that every table comes before the tables it references (rows can be deleted in this
        /// order), leaving out the tables whose rows the model seeds.
        /// </summary>
        /// <param name="model">The model.</param>
        /// <returns>The table names.</returns>
        private static List<string> DependantsFirst(IModel model)
        {
            var types = model.GetEntityTypes().Where(static t => t.GetTableName() is not null && !t.IsOwned()).ToList();
            var references = types
                .GroupBy(static t => t.GetTableName()!, StringComparer.Ordinal)
                .ToDictionary(
                    static g => g.Key,
                    g => g.SelectMany(static t => t.GetForeignKeys()).Select(static k => k.PrincipalEntityType.GetTableName()).OfType<string>().Where(name => name != g.Key).ToHashSet(),
                    StringComparer.Ordinal);
            var ordered = new List<string>();
            var visited = new HashSet<string>(StringComparer.Ordinal);

            void Visit(string table)
            {
                if (!visited.Add(table))
                {
                    return;
                }

                foreach (var dependant in references.Where(r => r.Value.Contains(table)).Select(static r => r.Key))
                {
                    Visit(dependant);
                }

                ordered.Add(table);
            }

            foreach (var table in references.Keys)
            {
                Visit(table);
            }

            // The rows the model seeds (a lookup table such as the news categories) belong to the schema, not to a test.
            var seeded = types.Where(static t => t.GetSeedData().Any()).Select(static t => t.GetTableName()!).ToHashSet(StringComparer.Ordinal);
            return [.. ordered.Where(table => !seeded.Contains(table))];
        }

        /// <summary>
        /// Builds the slot's databases again when they are missing, incomplete or of other models.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task that completes when the slot is ready.</returns>
        private async Task PrepareAsync(CancellationToken cancellationToken)
        {
            var master = new NpgsqlConnectionStringBuilder(MasterConnectionString).Database!;
            var organization = new NpgsqlConnectionStringBuilder(OrganizationConnectionString).Database!;
            await using (var read = new NpgsqlCommand("SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = @name", _lock))
            {
                read.Parameters.AddWithValue("name", master);
                if (await read.ExecuteScalarAsync(cancellationToken) is string hash && hash == ModelHash.Value)
                {
                    return;
                }
            }

            // The names come from the slot number and the hash is hexadecimal: nothing from input.
            foreach (var name in new[] { master, organization })
            {
                await TestDatabases.DropAsync(_lock, name, cancellationToken);
            }

            await using (var context = new MasterDbContext(MasterOptions))
            {
                await context.Database.EnsureCreatedAsync(cancellationToken);
            }

            await using (var context = new OrganizationDbContext(OrganizationOptions))
            {
                await context.Database.EnsureCreatedAsync(cancellationToken);
            }

            await using var mark = new NpgsqlCommand($"COMMENT ON DATABASE \"{master}\" IS '{ModelHash.Value}'", _lock);
            await mark.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
