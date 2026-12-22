using Serilog.Events;

namespace ODC.Web.Logging;

/// <summary>
/// Where the application log goes besides the console (configuration section <c>Logs</c>). Levels and per-namespace
/// overrides come from the standard <c>Serilog</c> section.
/// </summary>
public sealed class LoggingOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Logs";

    /// <summary>
    /// Gets or sets the log file path, relative to the content root. A new file starts every day; the date is inserted
    /// before the extension (<c>odc-20261026.log</c>).
    /// </summary>
    public string FilePath { get; set; } = "App_Data/logs/odc-.log";

    /// <summary>
    /// Gets or sets how many daily files are kept.
    /// </summary>
    public int RetainedFiles { get; set; } = 31;

    /// <summary>
    /// Gets or sets the database table of the log (created on first use); empty — no log in a database.
    /// </summary>
    public string DatabaseTable { get; set; } = "logs";

    /// <summary>
    /// Gets or sets how many days log rows are kept in the database.
    /// </summary>
    public int DatabaseRetentionDays { get; set; } = 90;

    /// <summary>
    /// Gets or sets the lowest level written to the database (the rest goes to the console and the files): request
    /// lines carry addresses and user identifiers, which need not live in a database for 90 days.
    /// </summary>
    public LogEventLevel DatabaseMinimumLevel { get; set; } = LogEventLevel.Warning;

    /// <summary>
    /// Gets or sets the form of the daily files: <see cref="LogFileFormat.Text"/> (lines to read, with the trace
    /// identifier of each) or <see cref="LogFileFormat.Json"/> (one compact JSON object per event with every property,
    /// for a shipper such as Vector, Fluent Bit or Promtail).
    /// </summary>
    public LogFileFormat FileFormat { get; set; } = LogFileFormat.Text;

    /// <summary>
    /// Gets or sets the lowest level sent to the OpenTelemetry collector (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>), when one
    /// is configured.
    /// </summary>
    public LogEventLevel CollectorMinimumLevel { get; set; } = LogEventLevel.Information;
}
