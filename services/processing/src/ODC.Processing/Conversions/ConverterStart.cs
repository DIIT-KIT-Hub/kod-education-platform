namespace ODC.Processing.Conversions;

/// <summary>
/// Before the port opens empties the folder of the conversions, then asks the program for its version: one that does not
/// answer is a warning, since the images need none.
/// </summary>
/// <param name="converter">The converter.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ConverterStart(DocumentConverter converter, ILogger<ConverterStart> logger) : BackgroundService
{
    /// <inheritdoc />
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // A folder that cannot be emptied stops the start: documents would stay in it.
        converter.Clean();
        return base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        if (!converter.IsConfigured || !await converter.ProbeAsync(stoppingToken))
        {
            LogNoAnswer();
        }
    }

    /// <summary>
    /// Logs a program that does not answer.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The converter (Conversion:Command) is not set or does not answer: no document is converted, images are")]
    private partial void LogNoAnswer();
}
