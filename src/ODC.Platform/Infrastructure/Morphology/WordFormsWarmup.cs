using System.Diagnostics;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Morphology;

/// <summary>
/// Reads the dictionary of the search as a process that answers requests starts, so that the first search does not wait for
/// it. It reads in the background: the process takes requests meanwhile, and a search that comes before the end waits for the
/// same reading. A process that answers no requests reads the dictionary only if it ever searches (an export of a search).
/// </summary>
/// <param name="forms">The forms of Ukrainian words.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class WordFormsWarmup(IWordForms forms, ILogger<WordFormsWarmup> logger) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = Task.Run(Read, CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Asks about a word, which reads the dictionary.
    /// </summary>
    private void Read()
    {
        try
        {
            var watch = Stopwatch.StartNew();
            _ = forms.FindForms("слово");
            LogRead(watch.ElapsedMilliseconds);
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException)
        {
            // Every search would fail the same way and say so; the start goes on.
            LogFailed(exception);
        }
    }

    /// <summary>
    /// Logs how long the reading took.
    /// </summary>
    /// <param name="milliseconds">The time.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The dictionary of the search was read in {Milliseconds} ms.")]
    private partial void LogRead(long milliseconds);

    /// <summary>
    /// Logs a dictionary that could not be read.
    /// </summary>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The dictionary of the search could not be read: words are not found in their other forms.")]
    private partial void LogFailed(Exception exception);
}
