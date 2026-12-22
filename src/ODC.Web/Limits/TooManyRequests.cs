using System.Threading.RateLimiting;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;

namespace ODC.Web.Limits;

/// <summary>
/// The answer to a request over a limit: 429 <c>too_many_requests</c> with <c>Retry-After</c> (audit RATE-11).
/// </summary>
internal static class TooManyRequests
{
    /// <summary>
    /// The error code of a request over a limit.
    /// </summary>
    public const string Code = "too_many_requests";

    /// <summary>
    /// Writes the answer.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="lease">The refusal: a limit of time tells when it has room again; one of requests under way at once does
    /// not, and is free again in a moment.</param>
    /// <returns>A task.</returns>
    public static Task WriteAsync(HttpContext context, RateLimitLease lease)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(lease);
        return WriteAsync(context, lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// Writes the answer.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="after">When to try again.</param>
    /// <returns>A task.</returns>
    public static Task WriteAsync(HttpContext context, TimeSpan after)
    {
        ArgumentNullException.ThrowIfNull(context);
        RetryAfter.Write(context.Response, after);
        return TypedResults.Problem(
            detail: Texts.T("Забагато запитів. Спробуйте трохи пізніше."),
            statusCode: StatusCodes.Status429TooManyRequests,
            extensions: new Dictionary<string, object?> { ["code"] = Code }).ExecuteAsync(context);
    }
}
