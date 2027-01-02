using System.Globalization;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Hosting;

namespace ODC.Processing.Recognition;

/// <summary>
/// <c>POST /v1/recognitions</c>: reads the words of a scan. What kind of a file it is the service sees from its content; the
/// request says nothing of it, not even a name, only how many pages are enough (<see cref="ProcessingHeaders.MaxPages"/>).
/// </summary>
internal static class RecognitionEndpoint
{
    /// <summary>
    /// Handles a request. The body is read only once the scan has its turn.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="recognizer">The recognizer.</param>
    /// <returns>A task.</returns>
    public static async Task HandleAsync(HttpContext context, ScanRecognizer recognizer)
    {
        if (!Refusals.HasLength(context, ProcessingLimits.MaxScanBytes, out _))
        {
            return;
        }

        var outcome = await recognizer.ReadAsync(context.Request.Body, PagesOf(context.Request.Headers, ProcessingHeaders.FirstPage, 1), PagesOf(context.Request.Headers, ProcessingHeaders.MaxPages, int.MaxValue), context.RequestAborted);
        context.RequestAborted.ThrowIfCancellationRequested();
        switch (outcome.Verdict)
        {
            case ScanVerdict.Read when outcome.Text is { } text:
                var frame = RecognitionFrame.Write(text);
                context.Response.ContentType = RecognitionFrame.ContentType;
                context.Response.ContentLength = frame.Length;
                await context.Response.Body.WriteAsync(frame, context.RequestAborted);
                break;
            case ScanVerdict.Busy:
                Refusals.Busy(context.Response);
                break;
            case ScanVerdict.NotReadable:
                Refusals.NoResult(context.Response, ProcessingOutcomes.NotAnImage);
                break;
            case ScanVerdict.TooComplex:
                Refusals.NoResult(context.Response, ProcessingOutcomes.TooComplex);
                break;
            default:
                Refusals.NoResult(context.Response, ProcessingOutcomes.Failed);
                break;
        }
    }

    /// <summary>
    /// A number of pages a request names: how many it asks for, or the one it begins with.
    /// </summary>
    /// <param name="headers">The headers of the request.</param>
    /// <param name="name">The header.</param>
    /// <param name="otherwise">What stands when it is left out or no whole number from 1.</param>
    /// <returns>The number.</returns>
    private static int PagesOf(IHeaderDictionary headers, string name, int otherwise)
        => headers[name] is [{ } text] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var pages) && pages > 0
            ? pages
            : otherwise;
}
