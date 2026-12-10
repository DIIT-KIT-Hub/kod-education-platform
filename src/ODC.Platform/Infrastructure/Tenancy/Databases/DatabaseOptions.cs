using System.ComponentModel.DataAnnotations;
using Npgsql;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The connection pools of the master database and of the log on one server (section <c>Database</c>; review R5-Q02).
/// Npgsql's own default is a pool of 100 connections per connection string, so a burst of requests (80 sign-ins at
/// once) could take every connection the PostgreSQL server has; the master's pool is limited here and applied to
/// <c>ConnectionStrings:Database</c> (and to <c>ConnectionStrings:Logs</c>), whatever the connection string says. With
/// the organizations' pools (<see cref="OrganizationOptions.MaxPoolSize"/>) one server needs at most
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
    /// Gets or sets the largest connection pool of the master database on one server (a request waits for a connection
    /// when every one is busy, up to the connection string's <c>Timeout</c>). The log shares it when it is written into
    /// the master database.
    /// </summary>
    [Range(5, 500)]
    public int MaxPoolSize { get; set; } = DefaultMaxPoolSize;

    /// <summary>
    /// Gets or sets the largest connection pool of the log on one server when it is written into a database of its own
    /// (<c>ConnectionStrings:Logs</c>; the sink writes batches from one thread).
    /// </summary>
    [Range(1, 20)]
    public int LogsMaxPoolSize { get; set; } = DefaultLogsMaxPoolSize;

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
    /// The connections one server of the cabinet may hold at once on the PostgreSQL server: the master's pool, the log's
    /// own pool (when it has a database of its own on the same server) and the pool of every organization's database.
    /// </summary>
    /// <param name="organizations">The organizations' databases.</param>
    /// <param name="organizationOptions">The settings of the organizations' databases.</param>
    /// <param name="separateLogs">Whether the log is written into a database of its own.</param>
    /// <returns>The connections.</returns>
    public int ConnectionsOfOneServer(int organizations, OrganizationOptions organizationOptions, bool separateLogs)
    {
        ArgumentNullException.ThrowIfNull(organizationOptions);
        return MaxPoolSize + (separateLogs ? LogsMaxPoolSize : 0) + (organizations * organizationOptions.MaxPoolSize);
    }

    /// <summary>
    /// The connections every server of the cabinet may hold at once, and those of the start (the migrations as the
    /// owners of the organizations' databases, without a pool, and the administration account).
    /// </summary>
    /// <param name="organizations">The organizations' databases.</param>
    /// <param name="organizationOptions">The settings of the organizations' databases.</param>
    /// <param name="separateLogs">Whether the log is written into a database of its own.</param>
    /// <returns>The connections.</returns>
    public int ConnectionsOfAllServers(int organizations, OrganizationOptions organizationOptions, bool separateLogs)
    {
        ArgumentNullException.ThrowIfNull(organizationOptions);
        return (organizationOptions.Servers * ConnectionsOfOneServer(organizations, organizationOptions, separateLogs)) + organizationOptions.MigrationParallelism + 1;
    }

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
