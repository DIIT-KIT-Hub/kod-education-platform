using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.Documents.Capture.Options;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Reads the text of a file with its lines, by the readers of the search; a scan only when the person asks for it, in the
/// processing service. Nothing of the file is kept, logged or counted but the outcome.
/// </summary>
internal sealed class CaptureReader : IDisposable
{
    /// <summary>
    /// A workbook: its reader gives the texts of the cells and leaves out the numbers, so what was read would mislead.
    /// </summary>
    private const string Workbook = ".xlsx";

    /// <summary>
    /// Reads the files.
    /// </summary>
    private readonly TextExtraction _extraction;

    /// <summary>
    /// The recognition of scans.
    /// </summary>
    private readonly CaptureScanOptions _scans;

    /// <summary>
    /// Asks the processing service.
    /// </summary>
    private readonly ITextRecognizer _recognizer;

    /// <summary>
    /// The turns.
    /// </summary>
    private readonly CaptureLane _lane;

    /// <summary>
    /// Counts the readings.
    /// </summary>
    private readonly OdcMetrics _metrics;

    /// <summary>
    /// Initializes a new instance of the <see cref="CaptureReader"/> class.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="scans">The settings of the recognition.</param>
    /// <param name="recognizer">Asks the processing service.</param>
    /// <param name="lane">The turns.</param>
    /// <param name="metrics">Counts the readings.</param>
    /// <param name="logger">The logger of the readers, which never write a word of a file.</param>
    public CaptureReader(
        IOptions<CaptureOptions> options,
        IOptions<CaptureScanOptions> scans,
        ITextRecognizer recognizer,
        CaptureLane lane,
        OdcMetrics metrics,
#pragma warning disable S6672 // the readers log under their own name, here as in the search: one category for what a file could not give
        ILogger<TextExtraction> logger)
#pragma warning restore S6672
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scans);
        _scans = scans.Value;
        _recognizer = recognizer;
        _lane = lane;
        _metrics = metrics;
        var limits = PdfLimits.Default with { Deadline = TimeSpan.FromSeconds(options.Value.TimeoutSeconds) };
        _extraction = new TextExtraction(limits, DocumentText.MaxTextBytes, logger, keepsLines: true, options.Value.Concurrency);
    }

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="person">Whoever asks: one file of theirs at a time.</param>
    /// <param name="fileName">The name of the file, which tells its type.</param>
    /// <param name="open">Opens the file.</param>
    /// <param name="recognize">Whether the words of a scan are to be recognized now.</param>
    /// <param name="recognized">The words of the scan recognized before, without their lines, if there are any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was read; a refusal only for a busy server or a service that does not answer.</returns>
    public async Task<Result<CaptureReading>> ReadAsync(
        Guid person,
        string fileName,
        Func<CancellationToken, Task<Stream>> open,
        bool recognize,
        string? recognized,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(open);
        using var place = _lane.Begin(person);
        if (place is null)
        {
            return CaptureLane.Busy();
        }

        var reading = await ReadTextAsync(fileName, open, recognize, recognized, cancellationToken);
        if (reading.IsSuccess)
        {
            _metrics.RecordCapture(reading.Value.Source.ToString(), reading.Value.State.ToString());
        }

        return reading;
    }

    /// <inheritdoc />
    public void Dispose() => _extraction.Dispose();

    /// <summary>
    /// What the readers of the search made of a file, for the rules.
    /// </summary>
    /// <param name="extracted">What they made of it.</param>
    /// <returns>The reading.</returns>
    private static CaptureReading Of(ExtractedText extracted) => extracted.State switch
    {
        DocumentTextState.Indexed when extracted.Text is { } text => new CaptureReading(CaptureState.Read, Text: CaptureText.Read(text), IsTruncated: extracted.IsTruncated),
        DocumentTextState.Unsupported => new CaptureReading(CaptureState.Unsupported),
        DocumentTextState.Failed => new CaptureReading(CaptureState.Failed),
        _ => new CaptureReading(CaptureState.NoText),
    };

    /// <summary>
    /// Takes a file into memory: the reader of its text and the recognition each need it whole.
    /// </summary>
    /// <param name="open">Opens it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<byte[]> LoadAsync(Func<CancellationToken, Task<Stream>> open, CancellationToken cancellationToken)
    {
        await using var stream = await open(cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    /// <summary>
    /// Reads the text of a file, or decides what becomes of a scan.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="open">Opens the file.</param>
    /// <param name="recognize">Whether the words of a scan are to be recognized now.</param>
    /// <param name="recognized">The words recognized before.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was read.</returns>
    private async Task<Result<CaptureReading>> ReadTextAsync(
        string fileName,
        Func<CancellationToken, Task<Stream>> open,
        bool recognize,
        string? recognized,
        CancellationToken cancellationToken)
    {
        if (Path.GetExtension(fileName).Equals(Workbook, StringComparison.OrdinalIgnoreCase))
        {
            return new CaptureReading(CaptureState.Unsupported);
        }

        byte[] content;
        ExtractedText extracted;
        using (var turn = await _lane.EnterAsync(cancellationToken))
        {
            if (turn is null)
            {
                return CaptureLane.Busy();
            }

            try
            {
                content = await LoadAsync(open, cancellationToken);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return new CaptureReading(CaptureState.Failed);
            }

            extracted = await _extraction.ExtractAsync(fileName, _ => Task.FromResult<Stream>(new MemoryStream(content, writable: false)), cancellationToken);
        }

        if (!Scans.IsScan(fileName, extracted))
        {
            return Of(extracted);
        }

        if (recognize && _scans.Enabled)
        {
            return await RecognizeAsync(content, cancellationToken);
        }

        if (recognized is not null)
        {
            return new CaptureReading(CaptureState.Read, CaptureSource.Recognized, CaptureText.Read(recognized, isRecognized: true), extracted.IsTruncated, CaptureLevel.Possible);
        }

        // The little text a scan has, a stamp or a number, is still read: what it gives is the file's own.
        var little = extracted.Text is { } text ? CaptureText.Read(text) : null;
        if (_scans.Enabled)
        {
            return new CaptureReading(CaptureState.NeedsRecognition, Text: little);
        }

        return new CaptureReading(little is null ? CaptureState.NoText : CaptureState.Read, Text: little, IsTruncated: extracted.IsTruncated);
    }

    /// <summary>
    /// Has the first pages of a scan recognized.
    /// </summary>
    /// <param name="content">The scan.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was read; the words may hold mistakes, so nothing of them is reliable.</returns>
    private async Task<Result<CaptureReading>> RecognizeAsync(byte[] content, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content, writable: false);
        var answer = await _recognizer.RecognizeLinesAsync(stream, content.Length, _scans.MaxPages, TimeSpan.FromSeconds(_scans.TimeoutSeconds), cancellationToken);
        return answer.Verdict switch
        {
            RecognitionVerdict.Recognized when answer.Text.Length > 0
                => new CaptureReading(CaptureState.Read, CaptureSource.Recognized, CaptureText.Read(answer.Text, isRecognized: true), answer.IsTruncated, CaptureLevel.Check),
            RecognitionVerdict.Recognized => new CaptureReading(CaptureState.NoText, CaptureSource.Recognized),
            RecognitionVerdict.Refused => new CaptureReading(CaptureState.Failed, CaptureSource.Recognized),
            RecognitionVerdict.Busy => CaptureLane.Busy(),
            _ => ProcessingErrors.Unavailable(),
        };
    }
}
