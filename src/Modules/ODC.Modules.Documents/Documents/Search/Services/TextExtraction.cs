using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Reads the text of the documents' files in a lane of its own (singleton): a few at once, each within the limits of its
/// reader, so a burst of large files never takes the server from the people at work. A file that cannot be read is an answer
/// with a reason, never an exception.
/// </summary>
/// <param name="limits">The limits of the PDF reader.</param>
/// <param name="maxTextBytes">The most bytes of text taken from one file.</param>
/// <param name="logger">The logger.</param>
/// <param name="keepsLines">Whether the text keeps its lines and the gaps between cells (<see cref="TextCollector"/>); the
/// search does without them.</param>
/// <param name="concurrency">How many files are read at once.</param>
internal sealed partial class TextExtraction(
    PdfLimits limits,
    int maxTextBytes,
    ILogger<TextExtraction> logger,
    bool keepsLines = false,
    int concurrency = TextExtraction.Concurrency) : IDisposable
{
    /// <summary>
    /// How many files are read at once unless it is said otherwise.
    /// </summary>
    public const int Concurrency = 2;

    /// <summary>
    /// How many letters a page has on the average when a PDF counts as read: a scan often carries a stamp, a number or the
    /// name of the program that made it as its only text.
    /// </summary>
    internal const int UsualLetters = 50;

    /// <summary>
    /// How the text of each type of file is read, by its extension.
    /// </summary>
    private static readonly Dictionary<string, Action<byte[], TextCollector>> Readers = new(StringComparer.OrdinalIgnoreCase)
    {
        [".docx"] = OfficeTextReader.ReadWord,
        [".xlsx"] = OfficeTextReader.ReadWorkbook,
        [".odt"] = OfficeTextReader.ReadOpenDocument,
        [".ods"] = OfficeTextReader.ReadOpenDocument,
        [".txt"] = PlainTextReader.Read,
        [".csv"] = PlainTextReader.Read,
        [".xml"] = PlainTextReader.Read,
        [".json"] = PlainTextReader.Read,
    };

    /// <summary>
    /// The places of the lane.
    /// </summary>
    private readonly SemaphoreSlim _lane = new(concurrency, concurrency);

    /// <summary>
    /// Reads the text of a file.
    /// </summary>
    /// <param name="fileName">Its name: the extension tells the type (the upload checked that the content agrees).</param>
    /// <param name="open">Opens the file; a <see cref="TextExtractionException"/> it throws is the answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The text, or why there is none.</returns>
    public async Task<ExtractedText> ExtractAsync(string fileName, Func<CancellationToken, Task<Stream>> open, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(open);
        var extension = Path.GetExtension(fileName);
        var isPdf = extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        var reader = Readers.GetValueOrDefault(extension);
        if (!isPdf && reader is null)
        {
            return ExtractedText.Unsupported;
        }

        await _lane.WaitAsync(cancellationToken);
        try
        {
            byte[] content;
            try
            {
                await using var stream = await open(cancellationToken);
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, cancellationToken);
                content = buffer.ToArray();
            }
            catch (TextExtractionException exception)
            {
                return ExtractedText.Failed(exception.Code);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogUnavailable(logger, exception);
                return ExtractedText.Failed(TextFailureCodes.Storage);
            }

            return await Task.Run(() => Read(content, isPdf, reader), cancellationToken);
        }
        finally
        {
            _ = _lane.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();

    /// <summary>
    /// Logs a file the storage did not give.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The file of a document could not be opened to index its text; it is tried again later")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a file whose text could not be read for an unforeseen reason.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The text of a document's file could not be read")]
    private static partial void LogUnexpected(ILogger logger, Exception exception);

    /// <summary>
    /// Reads the text of a file already in memory.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="isPdf">Whether it is a PDF.</param>
    /// <param name="reader">The reader of any other type.</param>
    /// <returns>The text, or why there is none.</returns>
    private ExtractedText Read(byte[] content, bool isPdf, Action<byte[], TextCollector>? reader)
    {
        try
        {
            var text = new TextCollector(maxTextBytes, keepsLines);
            var isWhole = true;
            var pages = 0;
            if (isPdf)
            {
                isWhole = PdfTextReader.Read(content, text, limits, out pages);
            }
            else
            {
                reader?.Invoke(content, text);
            }

            if (text.IsEmpty)
            {
                return ExtractedText.NoText;
            }

            var words = text.Finish();
            return new ExtractedText(DocumentTextState.Indexed, words, text.IsFull || !isWhole) { IsSparse = isPdf && words.Count(char.IsLetter) < (long)UsualLetters * pages };
        }
        catch (TextExtractionException exception)
        {
            return ExtractedText.Failed(exception.Code);
        }
        catch (Exception exception)
        {
            // Whatever a hostile or broken file brings about ends here, as the state of that file alone.
            LogUnexpected(logger, exception);
            return ExtractedText.Failed(TextFailureCodes.Unexpected);
        }
    }
}
