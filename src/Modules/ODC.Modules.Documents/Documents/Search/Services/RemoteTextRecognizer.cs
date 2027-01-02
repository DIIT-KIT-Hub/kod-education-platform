using System.Globalization;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Platform.Infrastructure.Processing;
using ODC.Processing.Core.Protocol;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Has the processing service recognize the words of scans. There is no other way: a scan is never opened in this process.
/// What comes back is held to the format, to UTF-8 and to the size of a kept text, and goes through the same sieve as the
/// text of any file (<see cref="TextCollector"/>: no control characters, none that would mark a match).
/// </summary>
/// <param name="client">The client of the service.</param>
/// <param name="options">The time of one scan.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RemoteTextRecognizer(ProcessingClient client, IOptions<RecognitionOptions> options, ILogger<RemoteTextRecognizer> logger) : ITextRecognizer
{
    /// <inheritdoc />
    public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => client.IsAliveAsync(cancellationToken);

    /// <inheritdoc />
    public Task<RecognitionAnswer> RecognizeAsync(Stream content, long length, int firstPage, int maxPages, CancellationToken cancellationToken)
        => SendAsync(
            content,
            length,
            [new(ProcessingHeaders.FirstPage, firstPage.ToString(CultureInfo.InvariantCulture)), new(ProcessingHeaders.MaxPages, maxPages.ToString(CultureInfo.InvariantCulture))],
            TimeSpan.FromSeconds(options.Value.TimeoutSeconds),
            keepsLines: false,
            cancellationToken);

    /// <inheritdoc />
    public async Task<RecognitionAnswer> RecognizeLinesAsync(Stream content, long length, int maxPages, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        var answer = await SendAsync(content, length, [new(ProcessingHeaders.MaxPages, maxPages.ToString(CultureInfo.InvariantCulture))], timeLimit, keepsLines: true, cancellationToken);

        // A card is proposed from the first pages alone: whatever follows them was left out.
        return answer with { IsTruncated = answer.IsTruncated || answer.NextPage > 0, NextPage = 0 };
    }

    /// <summary>
    /// Logs an answer that is not in the format.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "The processing service answered about a scan with something that is not its text")]
    private partial void LogUnreadable();

    /// <summary>
    /// Sends a scan and takes its text.
    /// </summary>
    /// <param name="content">The scan.</param>
    /// <param name="length">Its length.</param>
    /// <param name="headers">What the request says besides it.</param>
    /// <param name="timeLimit">How long the exchange may take.</param>
    /// <param name="keepsLines">Whether the lines of the text are kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    private async Task<RecognitionAnswer> SendAsync(Stream content, long length, List<KeyValuePair<string, string>> headers, TimeSpan timeLimit, bool keepsLines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (length is <= 0 or > ProcessingLimits.MaxScanBytes)
        {
            return new RecognitionAnswer(RecognitionVerdict.Refused);
        }

        var answer = await client.SendAsync(ProcessingRoutes.Recognitions, content, length, RecognitionFrame.MaxLength, headers, timeLimit, cancellationToken);
        switch (answer.Result)
        {
            case ProcessingResult.Done when RecognitionFrame.Read(answer.Content) is { } recognized:
                var text = new TextCollector(DocumentText.MaxTextBytes, keepsLines);
                text.Append(RecognizedWords.Mend(recognized.Text));
                return new RecognitionAnswer(RecognitionVerdict.Recognized, text.Finish(), recognized.IsTruncated || text.IsFull, text.IsFull ? 0 : recognized.NextPage);
            case ProcessingResult.Done:
                LogUnreadable();
                return new RecognitionAnswer(RecognitionVerdict.Unavailable);
            case ProcessingResult.NotAnImage or ProcessingResult.TooComplex or ProcessingResult.Failed:
                return new RecognitionAnswer(RecognitionVerdict.Refused);
            case ProcessingResult.Busy:
                return new RecognitionAnswer(RecognitionVerdict.Busy);
            default:
                return new RecognitionAnswer(RecognitionVerdict.Unavailable);
        }
    }
}
