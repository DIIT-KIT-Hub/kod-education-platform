using ODC.Processing.Core.Conversion;
using ODC.Processing.Core.Lanes;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Options;

namespace ODC.Processing.Conversions;

/// <summary>
/// Makes the PDFs, one at a time: LibreOffice takes most of the memory of the service.
/// </summary>
internal sealed partial class DocumentConverter : IDisposable
{
    /// <summary>
    /// How long a document waits for its turn. With a conversion's own time it stays below the cabinet's deadline.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The lane.
    /// </summary>
    private readonly WorkLane _lane;

    /// <summary>
    /// The program.
    /// </summary>
    private readonly ConverterProcess _program;

    /// <summary>
    /// The folder of the runs.
    /// </summary>
    private readonly string _folder;

    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger<DocumentConverter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentConverter"/> class.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="environment">Where the service lives.</param>
    /// <param name="logger">The logger.</param>
    public DocumentConverter(ConversionOptions options, IHostEnvironment environment, ILogger<DocumentConverter> logger)
    {
        _logger = logger;

        // A folder of the service's own inside the configured one: emptying it can never take anything else away.
        _folder = Path.Combine(Path.GetFullPath(options.WorkFolder, environment.ContentRootPath), "odc-processing");
        _lane = new WorkLane(places: 1, options.Waiting, LongestWait);
        _program = new ConverterProcess(
            new ConverterSettings(options.Command, _folder, TimeSpan.FromSeconds(options.TimeoutSeconds), ProcessingLimits.MaxPdfBytes),
            LogNotDeleted);
        IsConfigured = !string.IsNullOrWhiteSpace(options.Command);
    }

    /// <summary>
    /// Gets a value indicating whether a program is named.
    /// </summary>
    public bool IsConfigured { get; }

    /// <summary>
    /// Makes a PDF.
    /// </summary>
    /// <param name="docx">The upload, read once it has its turn.</param>
    /// <param name="cancellationToken">Stops the program.</param>
    /// <returns>How it went, or <see langword="null"/> when the lane is full.</returns>
    public async Task<ConversionOutcome?> ConvertAsync(Stream docx, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            LogNotConfigured();
            return new ConversionOutcome(ConversionVerdict.NotRun);
        }

        using var turn = await _lane.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return null;
        }

        var outcome = await _program.ToPdfAsync(docx, cancellationToken);
        Report(outcome);
        return outcome;
    }

    /// <summary>
    /// Empties the folder of what a stopped service left: every file there is an earlier run's.
    /// </summary>
    public void Clean()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Asks the program for its version.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it answered.</returns>
    public async Task<bool> ProbeAsync(CancellationToken cancellationToken)
    {
        using var turn = await _lane.EnterAsync(cancellationToken);
        if (turn is null)
        {
            // It is at work, which answers the question.
            return true;
        }

        var outcome = await _program.ProbeAsync(cancellationToken);
        Report(outcome);
        return outcome.Verdict == ConversionVerdict.Done;
    }

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();

    /// <summary>
    /// Tells the log how a run failed.
    /// </summary>
    /// <param name="outcome">How it ended.</param>
    private void Report(ConversionOutcome outcome)
    {
        if (outcome.Verdict != ConversionVerdict.Done)
        {
            LogFailed(outcome.Verdict, outcome.ExitCode, outcome.Said, outcome.Cause);
        }
    }

    /// <summary>
    /// Logs a run that gave nothing.
    /// </summary>
    /// <param name="verdict">How it ended.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="said">What the program wrote on its error stream.</param>
    /// <param name="cause">Why it could not be run.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter gave no result: {Verdict}, exit code {ExitCode}: {Said}")]
    private partial void LogFailed(ConversionVerdict verdict, int exitCode, string said, Exception? cause);

    /// <summary>
    /// Logs a conversion nobody can do.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "A document cannot be converted: Conversion:Command is empty")]
    private partial void LogNotConfigured();

    /// <summary>
    /// Logs a folder that stayed.
    /// </summary>
    /// <param name="exception">The reason.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A folder of a conversion could not be deleted")]
    private partial void LogNotDeleted(Exception exception);
}
