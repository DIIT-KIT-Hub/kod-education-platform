using System.Globalization;
using System.Text.RegularExpressions;
using Npgsql;
using NpgsqlTypes;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Web.Realtime;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.PostgreSQL.ColumnWriters;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.Outside.txt): the host's own log table (ConnectionStrings:Logs, else the master) gets its index there, never in an organization's database

namespace ODC.Web.Logging;

/// <summary>
/// Configures Serilog: the console, a daily rolling file and the <c>logs</c> table (warnings and errors only by default)
/// of the database <c>ConnectionStrings:Logs</c> — a database of its own, kept out of the master's backups — or, without
/// it, of the master database.
/// </summary>
internal static partial class LoggingExtensions
{
    /// <param name="builder">The web application builder.</param>
    extension(WebApplicationBuilder builder)
    {
        /// <summary>
        /// Replaces the default logging providers with Serilog.
        /// </summary>
        /// <returns>The builder.</returns>
        public WebApplicationBuilder AddApplicationLogging()
        {
            var options = builder.Configuration.GetSection(LoggingOptions.SectionName).Get<LoggingOptions>() ?? new LoggingOptions();
            var filePath = Path.GetFullPath(options.FilePath, builder.Environment.ContentRootPath);
            var connectionString = ConnectionStringOf(builder.Configuration);

            builder.Services.AddSerilog((services, logger) =>
            {
                logger
                    .ReadFrom.Configuration(builder.Configuration)
                    .ReadFrom.Services(services)
                    .Enrich.FromLogContext()
                    .Enrich.WithProperty("Application", "ODC")
                    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
                    .WriteTo.File(
                        filePath,
                        rollingInterval: RollingInterval.Day,
                        retainedFileCountLimit: options.RetainedFiles,
                        formatProvider: CultureInfo.InvariantCulture,
                        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}");

                if (!string.IsNullOrWhiteSpace(connectionString) && !string.IsNullOrWhiteSpace(options.DatabaseTable))
                {
                    logger.WriteTo.PostgreSQL(
                        connectionString,
                        options.DatabaseTable,
                        new Dictionary<string, ColumnWriterBase>
                        {
                            ["timestamp"] = new TimestampColumnWriter(NpgsqlDbType.TimestampTz),
                            ["level"] = new LevelColumnWriter(true, NpgsqlDbType.Varchar),
                            ["message"] = new RenderedMessageColumnWriter(NpgsqlDbType.Text),
                            ["message_template"] = new MessageTemplateColumnWriter(NpgsqlDbType.Text),
                            ["exception"] = new ExceptionColumnWriter(NpgsqlDbType.Text),
                            ["properties"] = new PropertiesColumnWriter(NpgsqlDbType.Jsonb),
                        },
                        restrictedToMinimumLevel: options.DatabaseMinimumLevel,
                        formatProvider: CultureInfo.InvariantCulture,
                        needAutoCreateTable: true,
                        retentionTime: TimeSpan.FromDays(options.DatabaseRetentionDays));
                }
            });

            return builder;
        }
    }

    /// <param name="app">The web application.</param>
    extension(WebApplication app)
    {
        /// <summary>
        /// Creates the log table, when the sink has not yet, with an index on the time (review L30): the sink deletes the
        /// rows past their retention by time and would read the whole table otherwise. In the master database the
        /// application role gets nothing of it (reviews R5-Q05, R2-X01): the log is written and pruned as the owner, the
        /// owner leaves the role no default privileges, and every grant of the role's privileges — at a start and before
        /// every operator command — takes from it whatever it holds of a table outside the master's model
        /// (<c>OrganizationDatabaseAdmin.GrantMasterAsync</c>), so a log table the sink creates at any time gives it
        /// nothing; the revocation here, in the statement that creates the table, keeps it so whatever the order. It runs only
        /// while the role holds something: this step comes after the start's lock is given back, and a revocation changes the
        /// table's row in the catalog even when there is nothing to take, so it met the grants of another server's start
        /// and ended that start with "tuple concurrently updated" (review R4-X03). A failure is logged and the start goes on.
        /// </summary>
        /// <returns>A task that completes when done.</returns>
        public async Task PrepareLogTableAsync()
        {
            var table = (app.Configuration.GetSection(LoggingOptions.SectionName).Get<LoggingOptions>() ?? new LoggingOptions()).DatabaseTable;
            if (ConnectionStringOf(app.Configuration) is not { Length: > 0 } connectionString || !TableName().IsMatch(table))
            {
                return;
            }

            var master = app.Services.GetRequiredService<MasterDatabase>();
            var logs = app.Configuration.GetConnectionString("Logs");
            var inMaster = string.IsNullOrWhiteSpace(logs)
                || (DatabaseOptions.LogsOnTheMasterServer(master.OwnerConnectionString, logs) && new NpgsqlConnectionStringBuilder(logs).Database == master.DatabaseName);
            var revoke = master.SeparateRole && inMaster
                ? RevokeHeld(table, master.ApplicationRole)
                : string.Empty;
            try
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(app.Lifetime.ApplicationStopping);
                await using var command = new NpgsqlCommand(
                    $"""
                    CREATE TABLE IF NOT EXISTS "{table}" (timestamp timestamptz, level varchar(50), message text, message_template text, exception text, properties jsonb);
                    CREATE INDEX IF NOT EXISTS "ix_{table}_timestamp" ON "{table}" (timestamp);
                    {revoke}
                    """,
                    connection);
                await command.ExecuteNonQueryAsync(app.Lifetime.ApplicationStopping);
            }
            catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException)
            {
                LogIndexFailed(app.Logger, table, exception);
            }
        }

        /// <summary>
        /// Logs one line per HTTP request. Static files and the real-time connection are logged at the Debug level, so the
        /// Information log shows pages and API calls; slow requests are warnings and failures errors.
        /// </summary>
        /// <returns>The web application.</returns>
        public WebApplication UseRequestLogging()
        {
            app.UseSerilogRequestLogging(static options =>
            {
                options.GetLevel = static (context, elapsed, exception) => LevelOf(context, elapsed, exception);
                options.EnrichDiagnosticContext = static (diagnostics, context) =>
                {
                    diagnostics.Set("ClientIp", context.Connection.RemoteIpAddress?.ToString());
                    diagnostics.Set("UserId", context.User.FindFirst(ODC.Platform.Infrastructure.Identity.SignIn.AppClaimTypes.Subject)?.Value);
                };
            });

            return app;
        }
    }

    /// <summary>
    /// The statement that takes from a role whatever was granted to it on a table, and touches nothing when nothing was.
    /// </summary>
    /// <param name="table">The table (a plain name: <see cref="TableName"/>).</param>
    /// <param name="role">The role.</param>
    /// <returns>The statement.</returns>
    internal static string RevokeHeld(string table, string role)
        => $"""
            DO $revoke$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) a JOIN pg_roles r ON r.oid = a.grantee
                           WHERE c.oid = to_regclass('"{table}"') AND r.rolname = '{role.Replace("'", "''", StringComparison.Ordinal)}') THEN
                    REVOKE ALL ON TABLE "{table}" FROM "{role.Replace("\"", "\"\"", StringComparison.Ordinal)}";
                END IF;
            END
            $revoke$;
            """;

    /// <summary>
    /// Logs that the log table could not be prepared.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="table">The table.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Warning, Message = "The log table {Table} or its index on the time could not be created")]
    private static partial void LogIndexFailed(Microsoft.Extensions.Logging.ILogger logger, string table, Exception exception);

    /// <summary>
    /// The database of the log, always with a small pool of its own (<c>Database:LogsMaxPoolSize</c>, instead of Npgsql's
    /// default of 100 connections; review R5-Q02): <c>ConnectionStrings:Logs</c>, else the master's owner account
    /// (<c>ConnectionStrings:Database</c>), which creates the log table and deletes its old rows — the master's
    /// application role has no DDL there (review R5-Q05), and the start counts this pool whenever the log is on the
    /// master's server (<c>DatabaseOptions.ConnectionsOfOneServer</c>).
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The connection string, or null.</returns>
    private static string? ConnectionStringOf(IConfiguration configuration)
    {
        var pools = DatabaseOptions.Read(configuration);
        if (configuration.GetConnectionString("Logs") is { Length: > 0 } logs)
        {
            return DatabaseOptions.Pooled(logs, pools.LogsMaxPoolSize);
        }

        return configuration.GetConnectionString("Database") is { Length: > 0 } master ? DatabaseOptions.Pooled(master, pools.LogsMaxPoolSize) : null;
    }

    /// <summary>
    /// A plain table name (lower-case letters, digits and underscores), safe to put into a statement.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^[a-z_][a-z0-9_]{0,50}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TableName();

    /// <summary>
    /// Chooses the level of a request log line.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="elapsed">The duration in milliseconds.</param>
    /// <param name="exception">The unhandled exception, if any.</param>
    /// <returns>The level.</returns>
    private static LogEventLevel LevelOf(HttpContext context, double elapsed, Exception? exception)
    {
        if (exception is not null || context.Response.StatusCode >= StatusCodes.Status500InternalServerError)
        {
            return LogEventLevel.Error;
        }

        // The real-time connection (the client hub) stays open as long as its page: not slowness.
        if (context.Request.Path.StartsWithSegments(LiveHub.Route, StringComparison.OrdinalIgnoreCase))
        {
            return LogEventLevel.Debug;
        }

        if (elapsed > 3000)
        {
            return LogEventLevel.Warning;
        }

        return IsInfrastructure(context.Request.Path) ? LogEventLevel.Debug : LogEventLevel.Information;
    }

    /// <summary>
    /// Determines whether a request is for a static asset, an image or a health probe rather than a page or the API.
    /// </summary>
    /// <param name="path">The request path.</param>
    /// <returns><see langword="true"/> for static files, images and health probes.</returns>
    private static bool IsInfrastructure(PathString path)
        => path.StartsWithSegments("/media", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase)
            || Path.HasExtension(path.Value);
}
