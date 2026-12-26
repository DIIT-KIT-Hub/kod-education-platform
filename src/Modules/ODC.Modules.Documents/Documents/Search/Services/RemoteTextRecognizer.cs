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
    public async Task<RecognitionAnswer> RecognizeAsync(Stream content, long length, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (length is <= 0 or > ProcessingLimits.MaxScanBytes)
        {
            return new RecognitionAnswer(RecognitionVerdict.Refused);
        }

        var answer = await client.SendAsync(ProcessingRoutes.Recognitions, content, length, RecognitionFrame.MaxLength, [], TimeSpan.FromSeconds(options.Value.TimeoutSeconds), cancellationToken);
        switch (answer.Result)
        {
            case ProcessingResult.Done when RecognitionFrame.Read(answer.Content) is { } recognized:
                var text = new TextCollector(DocumentText.MaxTextBytes);
                text.Append(recognized.Text);
                return new RecognitionAnswer(RecognitionVerdict.Recognized, text.Finish(), recognized.IsTruncated || text.IsFull);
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

    /// <summary>
    /// Logs an answer that is not in the format.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "The processing service answered about a scan with something that is not its text")]
    private partial void LogUnreadable();
}
