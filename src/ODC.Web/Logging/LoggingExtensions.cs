using System.Globalization;
using System.Text.RegularExpressions;
using Npgsql;
using NpgsqlTypes;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Modules;
using ODC.SharedKernel.Media;
using ODC.Web.Limits;
using ODC.Web.Realtime;
using ODC.Web.Telemetry;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.OpenTelemetry;
using Serilog.Sinks.PostgreSQL.ColumnWriters;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.Outside.txt): the host's own log table (ConnectionStrings:Logs, else the master) gets its index there, never in an organization's database

namespace ODC.Web.Logging;

/// <summary>
/// Configures Serilog: the console, a daily rolling file (text or JSON), the <c>logs</c> table (warnings and errors only by
/// default) of the database <c>ConnectionStrings:Logs</c> — a database of its own, kept out of the master's backups — or,
/// without it, of the master database, and the OpenTelemetry collector when <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> names one.
/// Every event carries the trace and span of its request (W3C identifiers, Serilog reads them from the current activity),
/// the same identifier the request's audit entries keep and its error answer gives as <c>traceId</c>: one value finds a
/// failure in every sink.
/// </summary>
internal static partial class LoggingExtensions
{
    /// <summary>
    /// The line of the text sinks: the time, the level, the source and the trace (empty outside a request).
    /// </summary>
    private const string TextTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {TraceId}: {Message:lj}{NewLine}{Exception}";

    /// <summary>
    /// The longest user agent kept on a request line.
    /// </summary>
    private const int MaxUserAgentLength = 256;

    /// <summary>
    /// The longest code of an answer the refusals with 503 are counted by.
    /// </summary>
    private const int MaxThrottledCodeLength = 64;

    /// <summary>
    /// The request item that holds how many answers the warning of a request answered 503 stands for.
    /// </summary>
    private static readonly object RefusalsItem = new();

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
            var telemetry = builder.Configuration.GetSection(TelemetryOptions.SectionName).Get<TelemetryOptions>() ?? new TelemetryOptions();
            var collector = OtlpSettings.Read(builder.Configuration, builder.Environment.IsDevelopment());
            var environment = builder.Environment.EnvironmentName;
            builder.Services.AddSingleton(LogSinkReports.Shared);
            builder.Services.AddHealthChecks().AddCheck<LogSinkHealth>("log", tags: [HealthCheckTags.Ready]);

            builder.Services.AddSerilog((services, logger) =>
            {
                // A sink that cannot write says so on the error stream, in a metric and in the readiness.
                LogSinkReports.Shared.Listen(services.GetService<OdcMetrics>());

                logger
                    .ReadFrom.Configuration(builder.Configuration)
                    .ReadFrom.Services(services)
                    .Enrich.FromLogContext()
                    .Enrich.WithProperty("Application", "ODC")
                    .Enrich.WithProperty("Service", ServiceNames.Of(builder.Configuration))
                    .Enrich.WithProperty("Version", OdcTelemetry.Version)
                    .Enrich.WithProperty("Environment", environment)
                    .Enrich.WithProperty("MachineName", Environment.MachineName)
                    .Enrich.WithProperty("ProcessId", Environment.ProcessId);
                SingleLineSink.Add(logger.WriteTo, static text => text.Console(formatProvider: CultureInfo.InvariantCulture, outputTemplate: TextTemplate));
                AddFile(logger, options, filePath);

                if (collector is not null)
                {
                    // The sink reads no variable itself (ignoreEnvironment): it would look at the process's environment alone,
                    // past the encrypted credentials and the settings files, and add whatever headers and addresses stand
                    // there to those given here. OtlpSettings and TelemetryResource read the same variables from the
                    // configuration, as the SDK does for the other two signals.
                    logger.WriteTo.OpenTelemetry(
                        sink =>
                        {
                            sink.Endpoint = collector.Endpoint.ToString();
                            if (collector.LogsEndpoint is { } logs)
                            {
                                sink.LogsEndpoint = logs.ToString();
                            }

                            sink.Protocol = collector.HttpProtobuf ? OtlpProtocol.HttpProtobuf : OtlpProtocol.Grpc;
                            sink.Headers = collector.Headers.ToDictionary(StringComparer.OrdinalIgnoreCase);
                            sink.RestrictedToMinimumLevel = options.CollectorMinimumLevel;
                            sink.FormatProvider = CultureInfo.InvariantCulture;
                            sink.ResourceAttributes = TelemetryResource.Of(builder.Configuration, telemetry.ServiceName, ServiceNames.Of(builder.Configuration), environment, OdcTelemetry.Version);
                        },
                        ignoreEnvironment: true);
                }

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
                            ["trace_id"] = new TraceColumnWriter(span: false),
                            ["span_id"] = new TraceColumnWriter(span: true),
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
        /// rows past their retention by time and would read the whole table otherwise. A table of an earlier version gets
        /// the columns of the trace and the span, and the trace an index of the rows that have one. In the master database the
        /// application role gets nothing of it (reviews R5-Q05, R2-X01): the log is written and pruned as the owner, the
        /// owner leaves the role no default privileges, and every grant of the role's privileges — at a start and before
        /// every operator command — takes from it whatever it holds of a table outside the master's model
        /// (<c>OrganizationDatabaseAdmin.GrantMasterAsync</c>), so a log table the sink creates at any time gives it
        /// nothing; the revocation here, in the statement that creates the table, keeps it so whatever the order. It runs only
        /// while the role holds something: this step comes after the start's lock is given back, and a revocation changes the
        /// table's row in the catalog even when there is nothing to take, so it met the grants of another server's start
        /// and ended that start with "tuple concurrently updated" (review R4-X03). A failure is logged and the start goes on.
        /// Without a table (<c>Logs:DatabaseTable</c> empty) nothing is opened at all.
        /// </summary>
        /// <returns>A task that completes when done.</returns>
        public async Task PrepareLogTableAsync()
        {
            var table = (app.Configuration.GetSection(LoggingOptions.SectionName).Get<LoggingOptions>() ?? new LoggingOptions()).DatabaseTable;
            if (string.IsNullOrWhiteSpace(table) || !TableName().IsMatch(table) || ConnectionStringOf(app.Configuration) is not { Length: > 0 } connectionString)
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
                    CREATE TABLE IF NOT EXISTS "{table}" (timestamp timestamptz, level varchar(50), message text, message_template text, exception text, properties jsonb, trace_id varchar(32), span_id varchar(16));
                    {AddTraceColumns(table)}
                    CREATE INDEX IF NOT EXISTS "ix_{table}_timestamp" ON "{table}" (timestamp);
                    CREATE INDEX IF NOT EXISTS "ix_{table}_trace_id" ON "{table}" (trace_id) WHERE trace_id IS NOT NULL;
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
        /// Logs one line per HTTP request — a canonical line, as Stripe calls it: besides the method, path, status and
        /// time it names the command or query that handled the request, the code of its error, how many database commands
        /// it sent and how long they took, the route, the organization, the person, the address and the user agent, and
        /// (as every event) its trace. Static files and the real-time connection are logged at the Debug level, so the
        /// Information log shows pages and API calls; slow requests are warnings and failures errors, while a 503 the
        /// server answered on purpose is a warning once a minute for each code of the answer (<see cref="LevelOf"/>).
        /// </summary>
        /// <returns>The web application.</returns>
        public WebApplication UseRequestLogging()
        {
            // The figures of the request (RequestStatistics): the pipeline and the database interceptors add to them.
            app.Use(static (context, next) =>
            {
                RequestStatistics.Begin();
                return next(context);
            });

            app.UseSerilogRequestLogging(static options =>
            {
                options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0} ms ({Handler} {ErrorCode}; {DbCommands} database commands, {DbMilliseconds:0.0} ms)";

                // The code of a printed copy opens the facts of its document: the log keeps the address without it.
                var values = options.GetMessageTemplateProperties;
                options.GetMessageTemplateProperties = (context, path, elapsed, status) => values(context, SecretPaths.Hide(path), elapsed, status);
                options.GetLevel = static (context, elapsed, exception) => LevelOf(context, elapsed, exception);
                options.EnrichDiagnosticContext = static (diagnostics, context) =>
                {
                    var statistics = RequestStatistics.Current;
                    diagnostics.Set("ClientIp", context.Connection.RemoteIpAddress?.ToString());
                    diagnostics.Set("UserId", context.User.FindFirst(ODC.Platform.Infrastructure.Identity.SignIn.AppClaimTypes.Subject)?.Value);
                    diagnostics.Set("Handler", statistics?.Request);
                    diagnostics.Set("ErrorCode", statistics?.ErrorCode);
                    diagnostics.Set("DbCommands", statistics?.DatabaseCommands ?? 0);
                    diagnostics.Set("DbMilliseconds", statistics?.DatabaseTime.TotalMilliseconds ?? 0d);
                    diagnostics.Set("Route", (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText);
                    diagnostics.Set("Organization", context.RequestServices.GetService<OrganizationContext>()?.Current?.Code);
                    diagnostics.Set("UserAgent", UserAgentOf(context));
                    if (RefusalsOf(context) is { } refusals)
                    {
                        // The one warning a minute of a code answered with 503 says how many answers it stands for.
                        diagnostics.Set("Refusals", refusals);
                    }
                };
            });

            return app;
        }
    }

    /// <summary>
    /// Adds the daily file. A file that reached <see cref="LoggingOptions.MaxFileMegabytes"/> is followed by another one of
    /// the same day (audit RATE-06): the sink's own limit of 1 GB ended the writing without a word until midnight, so a flood
    /// of anonymous requests left the rest of the day without a file log. The files go after
    /// <see cref="LoggingOptions.RetainedDays"/>, and at most <see cref="LoggingOptions.RetainedFiles"/> of them stay, which
    /// bounds the disk they take.
    /// </summary>
    /// <param name="logger">The configuration of the logger.</param>
    /// <param name="options">The options of the log.</param>
    /// <param name="path">The path of the file, before its date.</param>
    internal static void AddFile(LoggerConfiguration logger, LoggingOptions options, string path)
    {
        var limit = options.MaxFileMegabytes * 1024L * 1024L;
        var age = TimeSpan.FromDays(options.RetainedDays);
        if (options.FileFormat == LogFileFormat.Json)
        {
            logger.WriteTo.File(
                new CompactEventFormatter(),
                path,
                fileSizeLimitBytes: limit,
                rollingInterval: RollingInterval.Day,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: options.RetainedFiles,
                retainedFileTimeLimit: age);
            return;
        }

        SingleLineSink.Add(logger.WriteTo, text => text.File(
            path,
            outputTemplate: TextTemplate,
            formatProvider: CultureInfo.InvariantCulture,
            fileSizeLimitBytes: limit,
            rollingInterval: RollingInterval.Day,
            rollOnFileSizeLimit: true,
            retainedFileCountLimit: options.RetainedFiles,
            retainedFileTimeLimit: age));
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
    /// The statement that adds the columns of the trace and the span to a log table of an earlier version, and touches
    /// nothing when they are there (an <c>ALTER TABLE</c> would lock the table at every start).
    /// </summary>
    /// <param name="table">The table (a plain name: <see cref="TableName"/>).</param>
    /// <returns>The statement.</returns>
    internal static string AddTraceColumns(string table)
        => $"""
            DO $columns$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid = to_regclass('"{table}"') AND attname = 'trace_id' AND NOT attisdropped) THEN
                    ALTER TABLE "{table}" ADD COLUMN trace_id varchar(32), ADD COLUMN span_id varchar(16);
                END IF;
            END
            $columns$;
            """;

    /// <summary>
    /// Chooses the level of a request log line.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="elapsed">The duration in milliseconds.</param>
    /// <param name="exception">The unhandled exception, if any.</param>
    /// <returns>The level.</returns>
    internal static LogEventLevel LevelOf(HttpContext context, double elapsed, Exception? exception)
    {
        // A refusal of the maintenance is no failure: the gate tells of them once a minute, with their number.
        if (exception is null && MaintenanceMiddleware.Refused(context))
        {
            return LogEventLevel.Debug;
        }

        // Nor is a 503 the server answered on purpose (server_busy, image_busy, session_renewal_skipped,
        // signing_unavailable): as errors, one for each request, they filled the log and its table whenever a lane was
        // full, and anybody can fill a lane (review R4-C06). An exception that reached the log stays an error.
        if (exception is null && context.Response.StatusCode == StatusCodes.Status503ServiceUnavailable)
        {
            return LevelOfUnavailable(context);
        }

        if (exception is not null || context.Response.StatusCode >= StatusCodes.Status500InternalServerError)
        {
            return LogEventLevel.Error;
        }

        // The limit of an address tells of its refusals once a minute (audit RATE-06).
        if (AddressRateLimitMiddleware.Refused(context))
        {
            return LogEventLevel.Debug;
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
    /// Tells how many answers of one code the warning of a request answered 503 stands for: the answers since the warning
    /// before it, this one among them.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>The number, or <see langword="null"/> when the request's line is no such warning.</returns>
    internal static int? RefusalsOf(HttpContext context)
        => context.Items.TryGetValue(RefusalsItem, out var refusals) && refusals is int count ? count : null;

    /// <summary>
    /// The user agent of a request, cut to a length a log line can carry.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>The user agent, or null.</returns>
    private static string? UserAgentOf(HttpContext context)
    {
        var agent = context.Request.Headers.UserAgent.ToString();
        if (agent.Length == 0)
        {
            return null;
        }

        return agent.Length <= MaxUserAgentLength ? agent : agent[..MaxUserAgentLength];
    }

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
            // A log database of its own keeps the schemas its connection string names; in the master they are pinned
            // like everywhere else (review R2-B01).
            var inTheMaster = configuration.GetConnectionString("Database") is { Length: > 0 } database && DatabaseOptions.LogsInTheMaster(database, logs);
            return DatabaseOptions.Pooled(logs, pools.LogsMaxPoolSize, DatabaseOptions.LogSuffix, keepSearchPath: !inTheMaster);
        }

        return configuration.GetConnectionString("Database") is { Length: > 0 } master ? DatabaseOptions.Pooled(master, pools.LogsMaxPoolSize, DatabaseOptions.LogSuffix) : null;
    }

    /// <summary>
    /// A plain table name (lower-case letters, digits and underscores), safe to put into a statement.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^[a-z_][a-z0-9_]{0,50}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TableName();

    /// <summary>
    /// Chooses the level of the line of a request the server answered 503 without an exception reaching the log: a
    /// refusal it chose (a lane with no turn left, a service that is away), which whoever failed tells of by itself. One
    /// such line a minute for each code of the answer is a warning and carries the number of the answers since the one
    /// before (<see cref="RefusalsOf"/>); the others are ordinary lines, whatever time the refused request waited for its
    /// turn.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>The level.</returns>
    private static LogEventLevel LevelOfUnavailable(HttpContext context)
    {
        // The code is a constant of the server (the throttle keeps every kind); one that is not short counts with the rest.
        var code = RequestStatistics.Current?.ErrorCode is { Length: > 0 and <= MaxThrottledCodeLength } answered ? answered : "other";
        if (context.RequestServices.GetService<LogThrottle>() is not { } throttle)
        {
            return LogEventLevel.Warning;
        }

        if (throttle.Count("answered-503:" + code) is { } count)
        {
            context.Items[RefusalsItem] = count;
            return LogEventLevel.Warning;
        }

        var quiet = IsInfrastructure(context.Request.Path) || context.Request.Path.StartsWithSegments(LiveHub.Route, StringComparison.OrdinalIgnoreCase);
        return quiet ? LogEventLevel.Debug : LogEventLevel.Information;
    }

    /// <summary>
    /// Determines whether a request is for a static asset, an image or a health probe rather than a page or the API.
    /// </summary>
    /// <param name="path">The request path.</param>
    /// <returns><see langword="true"/> for static files, images and health probes.</returns>
    private static bool IsInfrastructure(PathString path)
        => path.StartsWithSegments(MediaUrls.Root, StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase)
            || Path.HasExtension(path.Value);
}
