namespace ODC.Platform.Endpoints;

/// <summary>
/// The <c>Cache-Control</c> of the answers a browser may keep. Every other answer of the API is <c>no-store</c>
/// (<see cref="Security.SecurityHeadersMiddleware"/>); both are <c>private</c>, since what they hold is served after an
/// access check and no shared cache may keep it.
/// </summary>
public static class CachePolicies
{
    /// <summary>
    /// What never changes under its address and every signed-in person may see (an avatar, an image of a published article):
    /// the browser keeps it for a year and asks no more.
    /// </summary>
    public const string PrivateImmutable = "private, max-age=31536000, immutable";

    /// <summary>
    /// What changes under its address or may be taken from the reader (the photo of a chat or a request, an image of a
    /// draft): the browser keeps it, but asks by its entity tag every time, and the access is checked again.
    /// </summary>
    public const string PrivateRevalidated = "private, no-cache";
}
