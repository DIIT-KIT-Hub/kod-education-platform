using Microsoft.AspNetCore.Http.Metadata;

namespace ODC.Platform.Endpoints;

/// <summary>
/// What an address that reads a body answers to one it cannot take. Routing alone would leave a request of another media type
/// to the 404 of unknown addresses, and the framework refuses a body over the limit with a bare status; here both answer
/// problem details with a <c>code</c>, like every refusal of the API (415 <c>unsupported_media_type</c>, 413
/// <c>bad_request</c>).
/// </summary>
internal static class RequestBodies
{
    /// <summary>
    /// The media type that lets routing choose the address whatever is sent; reading the body then refuses what it is not
    /// (415). It is no part of the API's description (<see cref="AnyMediaTypeOperationTransformer"/>).
    /// </summary>
    public const string AnyMediaType = "*/*";

    /// <summary>
    /// The convention of the finished endpoints: adds <see cref="AnyMediaType"/> to what an address accepts and a code to its
    /// bare refusals. An address that reads no body, or reads it itself, is left as it is.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    public static void Finish(EndpointBuilder endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var reads = false;
        for (var index = 0; index < endpoint.Metadata.Count; index++)
        {
            if (endpoint.Metadata[index] is IAcceptsMetadata accepts)
            {
                endpoint.Metadata[index] = new AcceptsMetadata([.. accepts.ContentTypes, AnyMediaType], accepts.RequestType, accepts.IsOptional);
                reads = true;
            }
        }

        if (reads && endpoint.RequestDelegate is { } handle)
        {
            endpoint.RequestDelegate = context => AnswerAsync(context, handle);
        }
    }

    /// <summary>
    /// Runs an endpoint and gives a refusal without a body (the framework's, of a body over the limit) its problem details.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="handle">The endpoint.</param>
    /// <returns>The task.</returns>
    private static async Task AnswerAsync(HttpContext context, RequestDelegate handle)
    {
        await handle(context);
        if (context.Response is { HasStarted: false, StatusCode: >= StatusCodes.Status400BadRequest and var status, ContentType: null, ContentLength: null })
        {
            var error = ApiEndpoints.UnreadableRequest(status);
            await TypedResults.Problem(
                detail: error.Message,
                statusCode: status,
                title: error.Code,
                extensions: new Dictionary<string, object?> { ["code"] = error.Code }).ExecuteAsync(context);
        }
    }
}
