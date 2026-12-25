using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Processing;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// At the start deletes what a stopped server left of its conversions and asks the converter for its version. One that does
/// not answer is a warning: everything but documents from templates works without it. With a processing service configured the
/// program on this server is not used, so nobody asks it; the readiness watches the service.
/// </summary>
/// <param name="converter">The converter.</param>
/// <param name="processing">Whether a processing service makes the PDFs instead.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ConversionCheckService(LibreOfficeConverter converter, IOptions<ProcessingOptions> processing, ILogger<ConversionCheckService> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            converter.DeleteStale();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogNotCleaned(logger, exception);
        }

        if (!processing.Value.IsConfigured && converter.IsConfigured && !await converter.ProbeAsync(stoppingToken))
        {
            LogNoAnswer(logger);
        }
    }

    /// <summary>
    /// Logs a folder that could not be read.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The cause.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The folder of the conversions (Documents:Conversion:WorkFolder) could not be cleaned")]
    private static partial void LogNotCleaned(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a converter that does not answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The converter of documents (Documents:Conversion:Command) does not answer: documents cannot be made from templates until it does or the setting is empty")]
    private static partial void LogNoAnswer(ILogger logger);
}
