using System.Text.Json;
using ODC.Channels.Core.Protocol;

namespace ODC.Gateway.Hosting;

/// <summary>
/// Reads and writes the bodies of the protocol.
/// </summary>
internal static class Bodies
{
    /// <summary>
    /// Reads a request whose length is declared and within the limit.
    /// </summary>
    /// <typeparam name="TRequest">The type of the request.</typeparam>
    /// <param name="context">The request.</param>
    /// <returns>The request, or <see langword="null"/>: the refusal is set then (400, 411 or 413).</returns>
    public static async Task<TRequest?> ReadAsync<TRequest>(HttpContext context)
        where TRequest : class
    {
        var length = context.Request.ContentLength ?? 0;
        if (length is <= 0 or > GatewayLimits.MaxBody)
        {
            context.Response.StatusCode = length <= 0 ? StatusCodes.Status411LengthRequired : StatusCodes.Status413PayloadTooLarge;
            return null;
        }

        TRequest? request;
        try
        {
            request = await JsonSerializer.DeserializeAsync<TRequest>(context.Request.Body, GatewayJson.Options, context.RequestAborted);
        }
        catch (JsonException)
        {
            request = null;
        }

        if (request is null)
        {
            Refusals.Refuse(context.Response, StatusCodes.Status400BadRequest, GatewayOutcomes.InvalidRequest);
        }

        return request;
    }

    /// <summary>
    /// Writes an answer with its length, which the cabinet asks for.
    /// </summary>
    /// <typeparam name="TAnswer">The type of the answer.</typeparam>
    /// <param name="context">The request.</param>
    /// <param name="answer">The answer.</param>
    /// <returns>A task.</returns>
    public static async Task WriteAsync<TAnswer>(HttpContext context, TAnswer answer)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(answer, GatewayJson.Options);
        context.Response.ContentType = GatewayJson.ContentType;
        context.Response.ContentLength = body.Length;
        await context.Response.Body.WriteAsync(body, context.RequestAborted);
    }
}
