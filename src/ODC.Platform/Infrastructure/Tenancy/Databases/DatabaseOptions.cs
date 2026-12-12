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
/// <see cref="ConnectionsOfOneServer"/>; the start warns when the servers would need more than PostgreSQL admits.
/// </summary>
public sealed class DatabaseOptions
{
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
    /// Gets or sets the largest connection pool of the master database's application connection on one server (a request
    /// waits for a connection when every one is busy, up to the connection string's <c>Timeout</c>); the application
    /// role's connection limit is this pool on every server and two more.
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
    /// start warns outside Development).
    /// </summary>
    public bool SeparateRole { get; set; } = true;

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
    /// Limits the pool of a connection string (a smaller minimum pool is lowered to fit). The same string and limit
    /// always give the same text, so two users of one database share one pool.
    /// </summary>
    /// <param name="connectionString">The connection string.</param>
    /// <param name="maxPoolSize">The largest pool.</param>
    /// <returns>The connection string with the limit.</returns>
    public static string Pooled(string connectionString, int maxPoolSize)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = maxPoolSize };
        if (builder.MinPoolSize > maxPoolSize)
        {
            builder.MinPoolSize = maxPoolSize;
        }

        return builder.ConnectionString;
    }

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
    /// The connections every server of the cabinet may hold at once, and those of the start (the migrations as the
    /// owners of the organizations' databases, without a pool, and the administration account).
    /// </summary>
    /// <param name="organizations">The organizations' databases.</param>
    /// <param name="organizationOptions">The settings of the organizations' databases.</param>
    /// <param name="logsOnThisServer">Whether the log is written on the master's PostgreSQL server.</param>
    /// <returns>The connections.</returns>
    public int ConnectionsOfAllServers(int organizations, OrganizationOptions organizationOptions, bool logsOnThisServer)
    {
        ArgumentNullException.ThrowIfNull(organizationOptions);
        return (organizationOptions.Servers * ConnectionsOfOneServer(organizations, organizationOptions, logsOnThisServer)) + organizationOptions.MigrationParallelism + 1;
    }

    /// <summary>
    /// The connection limit of the master's application role: its pool on every server and two more (as an
    /// organization's application role).
    /// </summary>
    /// <param name="servers">The servers of the cabinet (<see cref="OrganizationOptions.Servers"/>).</param>
    /// <returns>The limit.</returns>
    public int ApplicationConnectionLimit(int servers) => (MaxPoolSize * servers) + 2;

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
