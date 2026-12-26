namespace ODC.Processing.Recognition;

/// <summary>
/// Before the port opens empties the folder of the recognition, then asks the programs whether they are there, again and
/// again until they are: without them no scan is read, while the images and the conversions go on.
/// </summary>
/// <param name="recognizer">The recognizer.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RecognizerStart(ScanRecognizer recognizer, TimeProvider time, ILogger<RecognizerStart> logger) : BackgroundService
{
    /// <summary>
    /// How long it waits before it asks again.
    /// </summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // A folder that cannot be emptied stops the start: documents would stay in it.
        recognizer.Clean();
        return base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        if (!recognizer.IsConfigured)
        {
            LogNotConfigured();
            return;
        }

        while (!await recognizer.ProbeAsync(stoppingToken))
        {
            LogNoAnswer();
            await Task.Delay(Pause, time, stoppingToken);
        }
    }

    /// <summary>
    /// Logs a service that reads no scans.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "No scan is read: the programs (Recognition:Command, RasterizerCommand, PageCountCommand) are not set")]
    private partial void LogNotConfigured();

    /// <summary>
    /// Logs programs that do not answer.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Warning, Message = "No scan is read: a program of the recognition does not answer, or a language of Recognition:Languages is not installed")]
    private partial void LogNoAnswer();
}
