using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Composition.Options;
using ODC.Modules.Documents.Documents.Services;
using ODC.Processing.Core.Conversion;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// Makes the PDFs with LibreOffice on this very server (<see cref="ConverterProcess"/>): the converter of a cabinet without
/// a processing service. Its result is a PDF only when the server's own strict reader reads it (<see cref="ConvertedPdf"/>).
/// </summary>
/// <param name="options">The settings.</param>
/// <param name="environment">Where the application lives.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class LibreOfficeConverter(IOptions<ConversionOptions> options, IHostEnvironment environment, ILogger<LibreOfficeConverter> logger) : IDocumentConverter
{
    /// <summary>
    /// The error code of a failed conversion.
    /// </summary>
    public const string FailedCode = "conversion_failed";

    /// <inheritdoc />
    public bool IsConfigured => options.Value.IsConfigured;

    /// <summary>
    /// The failure an author sees: the cause is in the log, since only the operator can do something about it.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Failed()
        => new(FailedCode, Texts.T("Сервер не зміг перетворити документ на PDF. Спробуйте ще раз, а якщо помилка повториться, зверніться до адміністратора."), ErrorType.Unavailable);

    /// <inheritdoc />
    public async Task<Result<byte[]>> ToPdfAsync(byte[] docx, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        using var input = new MemoryStream(docx, writable: false);
        var outcome = await Program().ToPdfAsync(input, cancellationToken);
        Report(outcome);
        if (outcome.Result is not { } pdf)
        {
            return Failed();
        }

        if (ConvertedPdf.IsReadable(pdf))
        {
            return pdf;
        }

        LogUnreadableResult(logger);
        return Failed();
    }

    /// <summary>
    /// Asks the program for its version, so a wrong path is seen at the start and not by the first author.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it answered.</returns>
    public async Task<bool> ProbeAsync(CancellationToken cancellationToken)
    {
        var outcome = await Program().ProbeAsync(cancellationToken);
        Report(outcome);
        return outcome.Verdict == ConversionVerdict.Done;
    }

    /// <summary>
    /// Deletes the folders a server that was stopped during a conversion left behind.
    /// </summary>
    public void DeleteStale() => Program().DeleteStale();

    /// <summary>
    /// Logs a program that could not be run.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The cause.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents (Documents:Conversion:Command) could not be run")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a program that ended with an error.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="said">What it wrote on its error stream.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents ended with code {ExitCode}: {Said}")]
    private static partial void LogExit(ILogger logger, int exitCode, string said);

    /// <summary>
    /// Logs a program ended for its time.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="seconds">The limit.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents did not end within {Seconds} s and was stopped")]
    private static partial void LogTimeout(ILogger logger, int seconds);

    /// <summary>
    /// Logs a program ended for the size of its result.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents wrote more than a document's file may take and was stopped")]
    private static partial void LogTooLarge(ILogger logger);

    /// <summary>
    /// Logs a run without a result.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents ended without a PDF of an acceptable size")]
    private static partial void LogNoResult(ILogger logger);

    /// <summary>
    /// Logs a result the strict reader refuses.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents wrote a file the server does not read as a PDF")]
    private static partial void LogUnreadableResult(ILogger logger);

    /// <summary>
    /// Logs a folder that stayed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The reason.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A folder of a conversion could not be deleted")]
    private static partial void LogNotDeleted(ILogger logger, Exception exception);

    /// <summary>
    /// The program with its settings.
    /// </summary>
    /// <returns>The program.</returns>
    private ConverterProcess Program()
    {
        var folder = Path.GetFullPath(options.Value.WorkFolder, environment.ContentRootPath);
        var settings = new ConverterSettings(options.Value.Command, folder, TimeSpan.FromSeconds(options.Value.TimeoutSeconds), DocumentFileRules.MaxDocumentSize);
        return new ConverterProcess(settings, exception => LogNotDeleted(logger, exception));
    }

    /// <summary>
    /// Tells the log how a run failed.
    /// </summary>
    /// <param name="outcome">How it ended.</param>
    private void Report(ConversionOutcome outcome)
    {
        switch (outcome.Verdict)
        {
            case ConversionVerdict.NotRun when outcome.Cause is { } cause:
                LogFailed(logger, cause);
                break;
            case ConversionVerdict.EndedWithError:
                LogExit(logger, outcome.ExitCode, outcome.Said);
                break;
            case ConversionVerdict.TimedOut:
                LogTimeout(logger, options.Value.TimeoutSeconds);
                break;
            case ConversionVerdict.TooLarge:
                LogTooLarge(logger);
                break;
            case ConversionVerdict.NoResult:
                LogNoResult(logger);
                break;
        }
    }
}
