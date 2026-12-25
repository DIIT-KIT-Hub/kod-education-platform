using ODC.Processing.Core.Images;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Hosting;

namespace ODC.Processing.Images;

/// <summary>
/// <c>POST /v1/images</c>: encodes an upload and answers its renditions (<see cref="RenditionFrame"/>).
/// </summary>
internal static class ImagesEndpoint
{
    /// <summary>
    /// Handles a request. The body is read only once the image has its turn.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="encoder">The encoder.</param>
    /// <returns>A task.</returns>
    public static async Task HandleAsync(HttpContext context, ImageEncoder encoder)
    {
        if (!Refusals.HasLength(context, ProcessingLimits.MaxImageBytes, out var length))
        {
            return;
        }

        if (!TryReadRequest(context.Request.Headers, out var kind, out var area))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var outcome = await encoder.EncodeAsync(context.Request.Body, length, kind, area, context.RequestAborted);
        switch (outcome.Verdict)
        {
            case ImageVerdict.Encoded when outcome.Image is { } image:
                var frame = RenditionFrame.Write(image);
                context.Response.ContentType = RenditionFrame.ContentType;
                context.Response.ContentLength = frame.Length;
                await context.Response.Body.WriteAsync(frame, context.RequestAborted);
                break;
            case ImageVerdict.Busy:
                Refusals.Busy(context.Response);
                break;
            case ImageVerdict.TooManyPixels or ImageVerdict.TooSlow:
                Refusals.NoResult(context.Response, ProcessingOutcomes.TooComplex);
                break;
            default:
                Refusals.NoResult(context.Response, ProcessingOutcomes.NotAnImage);
                break;
        }
    }

    /// <summary>
    /// Reads what the request says of the image: each header once and exactly in its form.
    /// </summary>
    /// <param name="headers">The headers.</param>
    /// <param name="kind">What the image is for.</param>
    /// <param name="area">The part to keep, if one is named.</param>
    /// <returns>Whether the headers are in order.</returns>
    private static bool TryReadRequest(IHeaderDictionary headers, out ImageKind kind, out ImageArea? area)
    {
        area = null;
        kind = default;
        if (headers[ProcessingHeaders.ImageKind] is not [{ } name] || ImageRequest.KindOf(name) is not { } known)
        {
            return false;
        }

        kind = known;
        var areas = headers[ProcessingHeaders.ImageArea];
        if (areas.Count == 0)
        {
            return true;
        }

        if (areas is not [{ } text] || !ImageRequest.TryParse(text, out var part))
        {
            return false;
        }

        area = part;
        return true;
    }
}
