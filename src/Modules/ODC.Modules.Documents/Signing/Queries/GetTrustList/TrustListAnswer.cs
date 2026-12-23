using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Signing.Queries.GetTrustList;

/// <summary>
/// The answer with a file of the trust list: with its validators, so a conditional request gets <c>304 Not Modified</c>.
/// </summary>
internal static class TrustListAnswer
{
    /// <summary>
    /// Builds the answer.
    /// </summary>
    /// <param name="response">The response (its caching policy).</param>
    /// <param name="content">The content.</param>
    /// <param name="contentType">The media type.</param>
    /// <param name="etag">The entity tag.</param>
    /// <param name="lastModified">The modification time.</param>
    /// <returns>The result.</returns>
    public static FileContentHttpResult Of(HttpResponse response, byte[] content, string contentType, string etag, DateTimeOffset lastModified)
    {
        response.Headers.CacheControl = CachePolicies.PrivateRevalidated;
        return TypedResults.Bytes(content, contentType, lastModified: lastModified, entityTag: new EntityTagHeaderValue(etag));
    }
}
