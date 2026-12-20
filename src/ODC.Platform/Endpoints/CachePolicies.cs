namespace ODC.Platform.Endpoints;

/// <summary>
/// The <c>Cache-Control</c> of the answers a browser may keep. Every other answer of the API is <c>no-store</c>
/// (<see cref="Security.SecurityHeadersMiddleware"/>); both are <c>private</c>, since what they hold is served after an
/// access check and no shared cache may keep it.
/// </summary>
public static class CachePolicies
{
    /// <summary>
    /// What never changes under its address (an image, the photo of a message): the browser keeps it for a year and asks
    /// no more.
    /// </summary>
    public const string PrivateImmutable = "private, max-age=31536000, immutable";

    /// <summary>
    /// What changes under its address: the browser keeps it, but asks by its entity tag every time.
    /// </summary>
    public const string PrivateRevalidated = "private, no-cache";
}
