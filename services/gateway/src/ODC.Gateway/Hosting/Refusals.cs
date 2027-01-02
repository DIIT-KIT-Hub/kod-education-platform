using System.Globalization;
using ODC.Processing.Core.Protocol;

namespace ODC.Gateway.Hosting;

/// <summary>
/// Answers without a result: a status and a header that names the reason. There is never a body.
/// </summary>
internal static class Refusals
{
    /// <summary>
    /// Answers without a result.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="status">The status.</param>
    /// <param name="outcome">Why (<see cref="ODC.Channels.Core.Protocol.GatewayOutcomes"/>).</param>
    /// <param name="retryAfter">When to try again, if that is known.</param>
    public static void Refuse(HttpResponse response, int status, string outcome, TimeSpan? retryAfter = null)
    {
        response.StatusCode = status;
        response.Headers[ProcessingHeaders.Outcome] = outcome;
        if (retryAfter is { } wait)
        {
            response.Headers.RetryAfter = ((long)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }
    }
}
