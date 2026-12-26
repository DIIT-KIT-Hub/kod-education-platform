using System.Globalization;
using ODC.Processing.Core.Protocol;

namespace ODC.Processing.Hosting;

/// <summary>
/// Answers without a result: a status and, where the protocol names the reason, a header. There is never a body.
/// </summary>
internal static class Refusals
{
    /// <summary>
    /// How many seconds a client waits before it tries a full lane again.
    /// </summary>
    private const int RetryAfterSeconds = 10;

    /// <summary>
    /// The file gives no result, however often it is sent.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="outcome">Why (<see cref="ProcessingOutcomes"/>).</param>
    public static void NoResult(HttpResponse response, string outcome)
    {
        response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        response.Headers[ProcessingHeaders.Outcome] = outcome;
    }

    /// <summary>
    /// The lane is full, or the work cannot be done now.
    /// </summary>
    /// <param name="response">The answer.</param>
    public static void Busy(HttpResponse response)
    {
        response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        response.Headers[ProcessingHeaders.Outcome] = ProcessingOutcomes.Busy;
        response.Headers.RetryAfter = RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Checks the declared length of a body before anything of it is read.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limit">The most bytes.</param>
    /// <param name="length">The declared length.</param>
    /// <returns>Whether it may be read; otherwise the answer is set (411 or 413).</returns>
    public static bool HasLength(HttpContext context, long limit, out long length)
    {
        length = context.Request.ContentLength ?? 0;
        if (length > 0 && length <= limit)
        {
            return true;
        }

        context.Response.StatusCode = length <= 0 ? StatusCodes.Status411LengthRequired : StatusCodes.Status413PayloadTooLarge;
        return false;
    }
}
