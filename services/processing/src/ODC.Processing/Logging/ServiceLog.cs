using ODC.Processing.Options;
using Serilog;
using Serilog.Events;

namespace ODC.Processing.Logging;

/// <summary>
/// Sets up the log of the service: JSON lines, each with <c>Service=processing</c>.
/// </summary>
internal static class ServiceLog
{
    /// <summary>
    /// Replaces the default logging.
    /// </summary>
    /// <param name="builder">The application's builder.</param>
    /// <param name="options">The settings.</param>
    public static void Add(WebApplicationBuilder builder, LogOptions options)
    {
        var path = string.IsNullOrWhiteSpace(options.FilePath) ? null : Path.GetFullPath(options.FilePath, builder.Environment.ContentRootPath);
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(
            logger =>
            {
                logger
                    .MinimumLevel.Information()
                    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                    .Enrich.FromLogContext()
                    .Enrich.WithProperty("Service", "processing")
                    .Enrich.WithProperty("MachineName", Environment.MachineName)
                    .WriteTo.Console(new ClefFormatter());
                if (path is not null)
                {
                    logger.WriteTo.File(
                        new ClefFormatter(),
                        path,
                        rollingInterval: RollingInterval.Day,
                        fileSizeLimitBytes: options.MaxFileMegabytes * 1024L * 1024L,
                        rollOnFileSizeLimit: true,
                        retainedFileCountLimit: options.RetainedFiles);
                }
            },
            preserveStaticLogger: true);
    }
}
