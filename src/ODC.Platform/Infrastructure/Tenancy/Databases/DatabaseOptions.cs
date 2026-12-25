using System.ComponentModel.DataAnnotations;
using Npgsql;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The connection pools of the master database and of the log on one server (section <c>Database</c>; review R5-Q02)
/// and whether the master is served by an application role of its own (<see cref="SeparateRole"/>, review R5-Q05).
/// Npgsql's own default is a pool of 100 connections per connection string, so a burst of requests (80 sign-ins at
/// once) could take every connection the PostgreSQL server has; the master's pool is limited here and applied to the
/// application's connection of the master (<see cref="MasterDatabase.ApplicationConnectionString"/>) and the log's own
/// pool to its connection (<c>ConnectionStrings:Logs</c>, else the master's owner), whatever the connection strings say.
/// With the organizations' pools (<see cref="OrganizationOptions.MaxPoolSize"/>) one server needs at most
/// <see cref="ConnectionsOfOneServer"/>; the start warns when the servers, their work outside the pools, an operator
/// command and a start would need more than PostgreSQL admits (<see cref="ConnectionsOfAllServers"/>, review R5-V09).
/// </summary>
public sealed class DatabaseOptions
{
    /// <summary>
    /// The name the cabinet's connections give the server (<c>application_name</c> in <c>pg_stat_activity</c> and the
    /// server's log) unless the connection string names one. Npgsql names its pools by it in the metrics too
    /// (<c>db.client.connection.pool.name</c>), so the pools of different work add a suffix.
    /// </summary>
    public const string ApplicationName = "odc";

    /// <summary>
    /// What the log's pool adds to the name.
    /// </summary>
    public const string LogSuffix = "-log";

    /// <summary>
    /// What the pools of the organizations' databases add to the name: one name for all of them, since a metric never names
    /// an organization (<c>datname</c> of <c>pg_stat_activity</c> tells them apart).
    /// </summary>
    public const string OrganizationSuffix = "-org";

    /// <summary>
    /// The name of the sessions that hold the cabinet's advisory locks (<see cref="MasterLocks"/>).
    /// </summary>
    public const string LockApplicationName = "odc-lock";

    /// <summary>
    /// The schemas every session of the cabinet looks a bare name up in (review R2-B01): <c>public</c> alone, after
    /// <c>pg_catalog</c>, which PostgreSQL always searches first when it is not named. The server's default,
    /// <c>"$user", public</c>, begins with a schema named like the role: whoever could create one there put functions and
    /// tables of their own in front of the cabinet's, and the owner's migrations ran them with the owner's rights. It is
    /// sent as the session begins, which outranks what a role, a database or the server sets and is what a pooled
    /// connection returns to.
    /// </summary>
    public const string SearchPath = "public";

    /// <summary>
    /// The schemas of a session that asks nothing but PostgreSQL itself (the locks, the check of what an application role
    /// left behind: <see cref="ApplicationRoleObjects"/>): no function or operator somebody put into <c>public</c> takes
    /// part in it.
    /// </summary>
    public const string CatalogSearchPath = "pg_catalog";

    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Database";

    /// <summary>
    /// The default pool of the master database on one server.
    /// </summary>
    public const int DefaultMaxPoolSize = 30;

    /// <summary>
    /// The default pool of a log database of its own on one server.
    /// </summary>
    public const int DefaultLogsMaxPoolSize = 2;

    /// <summary>
    /// The connections of the master's application role one server holds outside its pool for the locks of organizations'
    /// lives (<c>MasterLocks</c>, each on a connection of its own for the whole work; reviews R5-V09, R5-Y05): the lifecycle
    /// lock of the background work's round (a creation or a deletion, one at a time; a preparation a start put off is still
    /// counted with that start), the
    /// lifecycle lock of a deletion a request finishes, the lifecycle lock of another request of the administration (a
    /// suspension, a resumption, a rotation of the passwords) and the lock of the platform's
    /// administrators (<c>PlatformAdministrators</c>, one request of the server at a time), which a suspension takes besides.
    /// </summary>
    public const int LockConnectionsPerServer = 4;

    /// <summary>
    /// The connections one server holds outside its pools while it works (reviews R5-V09, R5-Y05): the locks of
    /// <see cref="LockConnectionsPerServer"/>, the lock of a trail's archives a deletion takes (the master's owner) and two
    /// connections of the work (a creation's: the administration account, then the owner's migration; a deletion's: the
    /// owner's export of the trail, then the administration account's drop).
    /// </summary>
    public const int WorkConnectionsPerServer = LockConnectionsPerServer + 3;

    /// <summary>
    /// The master's application connections one operator command uses (one step at a time; a step in a scope of its own
    /// may hold a second).
    /// </summary>
    public const int OperatorMasterConnections = 2;

    /// <summary>
    /// The connections one operator command holds outside the pools: <c>pg_dump</c> or <c>pg_restore</c> (the
    /// organization's owner) or the administration account, the lock of a trail's archives (the master's owner) and the
    /// lifecycle lock of the organization it works on (the master's application role; review R5-Y05).
    /// </summary>
    public const int OperatorWorkConnections = 3;

    /// <summary>
    /// Gets or sets the largest connection pool of the master database's application connection on one server (a request
    /// waits for a connection when every one is busy, up to the connection string's <c>Timeout</c>); the application
    /// role's connection limit is this pool on every server and on one operator command, with the locks besides
    /// (<see cref="ApplicationConnectionLimit"/>).
    /// </summary>
    [Range(5, 500)]
    public int MaxPoolSize { get; set; } = DefaultMaxPoolSize;

    /// <summary>
    /// Gets or sets the largest connection pool of the log on one server (the sink writes batches from one thread): of
    /// <c>ConnectionStrings:Logs</c>, else of the master's owner account, which creates the log table and deletes its old
    /// rows.
    /// </summary>
    [Range(1, 20)]
    public int LogsMaxPoolSize { get; set; } = DefaultLogsMaxPoolSize;

    /// <summary>
    /// Gets or sets a value indicating whether the master database is served by an application role of its own,
    /// <c>&lt;master&gt;_app</c> (review R5-Q05): it reads and writes the data and only reads and adds entries of the
    /// platform's audit trail, while the account of <c>ConnectionStrings:Database</c> owns the tables and runs the
    /// migrations. Off, or without a password in that connection string, the requests run as the owner, as before (the
    /// start warns, in every environment).
    /// </summary>
    public bool SeparateRole { get; set; } = true;

    /// <summary>
    /// Gets or sets the oldest PostgreSQL release the operator trusts (e.g. <c>19.1</c>): it raises the minimum of its
    /// major release (<see cref="PostgresReleases"/>) after a security bulletin newer than this release of the cabinet,
    /// for the warning of the start, the readiness and the client tools; a lower one changes nothing.
    /// </summary>
    [RegularExpression(@"^\d{2}\.\d{1,3}$", ErrorMessage = "Database:MinimumServerVersion має бути випуском PostgreSQL, наприклад 19.1.")]
    public string? MinimumServerVersion { get; set; }

    /// <summary>
    /// Reads the settings from the configuration before the options exist (the connection strings are built while the
    /// services are registered); a value that does not bind or is out of range keeps its default here, and the check of
    /// the settings at the start refuses it.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The settings.</returns>
    public static DatabaseOptions Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(SectionName);
        return new DatabaseOptions
        {
            MaxPoolSize = Within(section[nameof(MaxPoolSize)], 5, 500, DefaultMaxPoolSize),
            LogsMaxPoolSize = Within(section[nameof(LogsMaxPoolSize)], 1, 20, DefaultLogsMaxPoolSize),
            SeparateRole = !bool.TryParse(section[nameof(SeparateRole)], out var separate) || separate,
        };
    }

    /// <summary>
    /// The name of a pool's connections.
    /// </summary>
    /// <param name="configured">The name the connection string gives, if any.</param>
    /// <param name="suffix">What the pool adds to it, if anything.</param>
    /// <returns>The name.</returns>
    public static string NameOf(string? configured, string? suffix)
        => (string.IsNullOrEmpty(configured) ? ApplicationName : configured) + suffix;

    /// <summary>
    /// Limits the pool of a connection string (a smaller minimum pool is lowered to fit) and pins its schemas
    /// (<see cref="SearchPath"/>). The same string and limit always give the same text, so two users of one database
    /// share one pool.
    /// </summary>
    /// <param name="connectionString">The connection string.</param>
    /// <param name="maxPoolSize">The largest pool.</param>
    /// <param name="nameSuffix">What the pool adds to the connections' name (<see cref="LogSuffix"/>), if anything.</param>
    /// <param name="keepSearchPath">Whether the string's own schemas stay: only for a database that is not the cabinet's
    /// (a log database of its own, whose table may stand in a schema of the operator's choice).</param>
    /// <returns>The connection string with the limit.</returns>
    public static string Pooled(string connectionString, int maxPoolSize, string? nameSuffix = null, bool keepSearchPath = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = maxPoolSize };
        builder.ApplicationName = NameOf(builder.ApplicationName, nameSuffix);

        if (!keepSearchPath)
        {
            builder.SearchPath = SearchPath;
        }

        if (builder.MinPoolSize > maxPoolSize)
        {
            builder.MinPoolSize = maxPoolSize;
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// The connections of a start outside the pools (reviews R5-V09, R5-Y05): the start's lock and, for each organization
    /// prepared at once (<see cref="OrganizationOptions.MigrationParallelism"/>), its lifecycle lock (the master's
    /// application role), the administration account's connection with the check that a role signs in beside it, then
    /// the owner's migration.
    /// </summary>
    /// <param name="migrationParallelism">How many organizations are prepared at once.</param>
    /// <returns>The connections.</returns>
    public static int ConnectionsOfStart(int migrationParallelism) => 1 + (3 * migrationParallelism);

    /// <summary>
    /// Whether the log is written on the PostgreSQL server of the master database: into the master itself (no
    /// <c>ConnectionStrings:Logs</c>) or into a database of its own on the same host and port. Its pool then counts
    /// against that server's connections.
    /// </summary>
    /// <param name="masterConnectionString">The master database's connection string.</param>
    /// <param name="logsConnectionString">The log's own connection string (<c>ConnectionStrings:Logs</c>), or null.</param>
    /// <returns>The result.</returns>
    public static bool LogsOnTheMasterServer(string masterConnectionString, string? logsConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(masterConnectionString);
        if (string.IsNullOrWhiteSpace(logsConnectionString))
        {
            return true;
        }

        var master = new NpgsqlConnectionStringBuilder(masterConnectionString);
        var logs = new NpgsqlConnectionStringBuilder(logsConnectionString);
        return string.Equals(master.Host, logs.Host, StringComparison.OrdinalIgnoreCase) && master.Port == logs.Port;
    }

    /// <summary>
    /// Whether the log takes connections of the master's PostgreSQL server: it is written into a table
    /// (<c>Logs:DatabaseTable</c>, which only an empty value turns off) and there
    /// (<see cref="LogsOnTheMasterServer"/>).
    /// </summary>
    /// <param name="masterConnectionString">The master database's connection string.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The result.</returns>
    public static bool LogTableOnTheMasterServer(string masterConnectionString, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var table = configuration["Logs:DatabaseTable"];
        return (table is null || !string.IsNullOrWhiteSpace(table))
            && LogsOnTheMasterServer(masterConnectionString, configuration.GetConnectionString("Logs"));
    }

    /// <summary>
    /// Whether the log's own connection string (<c>ConnectionStrings:Logs</c>) names the master database: its account must
    /// then be let into it (audit DB-05).
    /// </summary>
    /// <param name="masterConnectionString">The master database's connection string.</param>
    /// <param name="logsConnectionString">The log's own connection string, or null.</param>
    /// <returns>The result (<see langword="false"/> without a connection string of its own: the log writes as the owner).</returns>
    public static bool LogsInTheMaster(string masterConnectionString, string? logsConnectionString)
        => !string.IsNullOrWhiteSpace(logsConnectionString)
            && LogsOnTheMasterServer(masterConnectionString, logsConnectionString)
            && string.Equals(new NpgsqlConnectionStringBuilder(masterConnectionString).Database, new NpgsqlConnectionStringBuilder(logsConnectionString).Database, StringComparison.Ordinal);

    /// <summary>
    /// The connections one server of the cabinet may hold at once on the PostgreSQL server: the master's application
    /// pool, the log's own pool (whenever the log is written on that server: into the master — it has a pool of its own
    /// there, the owner's — or into a database of its own there; <see cref="LogsOnTheMasterServer"/>) and the pool of
    /// every organization's database.
    /// </summary>
    /// <param name="organizations">The organizations' databases.</param>
    /// <param name="organizationOptions">The settings of the organizations' databases.</param>
    /// <param name="logsOnThisServer">Whether the log is written on the master's PostgreSQL server.</param>
    /// <returns>The connections.</returns>
    public int ConnectionsOfOneServer(int organizations, OrganizationOptions organizationOptions, bool logsOnThisServer)
    {
        ArgumentNullException.ThrowIfNull(organizationOptions);
        return MaxPoolSize + (logsOnThisServer ? LogsMaxPoolSize : 0) + (organizations * organizationOptions.MaxPoolSize);
    }

    /// <summary>
    /// The connections one operator command (<c>backup</c>, <c>audit-archive</c>, <c>outbox</c>, …; run one at a time,
    /// e.g. a nightly backup) may hold while the servers work (review R5-V09). It is a process of the cabinet with the
    /// same pools, working one step at a time: <see cref="OperatorMasterConnections"/> of the master's application role,
    /// the log's pool (on this server), one connection per organization — a command over every organization leaves each
    /// one's pooled connection open up to a minute after it went on (<c>ConnectionIdleLifetime</c>) — and
    /// <see cref="OperatorWorkConnections"/> outside the pools. <c>migrate</c> is a start
    /// (<see cref="ConnectionsOfStart"/>).
    /// </summary>
    /// <param name="organizations">The organizations' databases.</param>
    /// <param name="logsOnThisServer">Whether the log is written on the master's PostgreSQL server.</param>
    /// <returns>The connections.</returns>
    public int ConnectionsOfOperatorCommand(int organizations, bool logsOnThisServer)
        => OperatorMasterConnections + (logsOnThisServer ? LogsMaxPoolSize : 0) + organizations + OperatorWorkConnections;

    /// <summary>
    /// The connections every process of the cabinet may hold at once (review R5-V09; a worker has the pools of a server): the pools of each
    /// (<see cref="ConnectionsOfOneServer"/>) and their work outside the pools (<see cref="WorkConnectionsPerServer"/>),
    /// one operator command (<see cref="ConnectionsOfOperatorCommand"/>) and one start — the processes start one at a time,
    /// under the start's lock, while the others work (<see cref="ConnectionsOfStart"/>).
    /// </summary>
    /// <param name="organizations">The organizations' databases.</param>
    /// <param name="organizationOptions">The settings of the organizations' databases.</param>
    /// <param name="logsOnThisServer">Whether the log is written on the master's PostgreSQL server.</param>
    /// <returns>The connections.</returns>
    public int ConnectionsOfAllServers(int organizations, OrganizationOptions organizationOptions, bool logsOnThisServer)
    {
        ArgumentNullException.ThrowIfNull(organizationOptions);
        return (organizationOptions.ProcessCount() * (ConnectionsOfOneServer(organizations, organizationOptions, logsOnThisServer) + WorkConnectionsPerServer))
            + ConnectionsOfOperatorCommand(organizations, logsOnThisServer)
            + ConnectionsOfStart(organizationOptions.MigrationParallelism);
    }

    /// <summary>
    /// The connection limit of the master's application role (reviews R5-V09, R5-Y05): its pool in every process and in one
    /// operator command (a process with the same pool: a limit is a ceiling, not a reservation, so it admits all of it and
    /// a nightly backup is never refused during a burst of sign-ins), the locks of every process
    /// (<see cref="LockConnectionsPerServer"/>), the lifecycle lock of the operator command, the lifecycle locks of a start
    /// (one per organization prepared at once) and two more (the start's check that the role signs in with its derived
    /// password, one to spare).
    /// </summary>
    /// <param name="processes">The processes that open the databases (<see cref="OrganizationOptions.ProcessCount"/>).</param>
    /// <param name="migrationParallelism">How many organizations a start prepares at once
    /// (<see cref="OrganizationOptions.MigrationParallelism"/>).</param>
    /// <returns>The limit.</returns>
    public int ApplicationConnectionLimit(int processes, int migrationParallelism)
        => (MaxPoolSize * (processes + 1)) + (LockConnectionsPerServer * processes) + 1 + migrationParallelism + 2;

    /// <summary>
    /// Reads a whole number of a range, else the default.
    /// </summary>
    /// <param name="value">The configured text.</param>
    /// <param name="minimum">The smallest value.</param>
    /// <param name="maximum">The largest value.</param>
    /// <param name="fallback">The default.</param>
    /// <returns>The number.</returns>
    private static int Within(string? value, int minimum, int maximum, int fallback)
        => int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var number) && number >= minimum && number <= maximum ? number : fallback;
}
