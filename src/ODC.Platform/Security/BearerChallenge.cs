using Microsoft.Net.Http.Headers;

namespace ODC.Platform.Security;

/// <summary>
/// The challenge every 401 of the cabinet carries (RFC 9110 §15.5.2: a 401 MUST name a challenge in
/// <c>WWW-Authenticate</c>; RFC 9068 §4 and RFC 6750 §3 for an access token). The access token is a bearer token the
/// browser sends in a cookie, so the scheme is <c>Bearer</c>; a browser shows no dialog of its own for it. An answer to a
/// token that was presented and no longer stands says <c>invalid_token</c> (RFC 6750 §3.1), an answer to a request without
/// one names the scheme alone, as that section asks.
/// </summary>
public static class BearerChallenge
{
    /// <summary>
    /// The challenge of a request that presented nothing.
    /// </summary>
    public const string Plain = "Bearer";

    /// <summary>
    /// The challenge of a request whose token expired, was revoked or is no token of the cabinet.
    /// </summary>
    public const string InvalidToken = "Bearer error=\"invalid_token\"";

    /// <summary>
    /// Writes the challenge of an answer that is about to be sent.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="tokenRefused">Whether the request presented a sign-in that no longer stands.</param>
    public static void Write(HttpResponse response, bool tokenRefused)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers[HeaderNames.WWWAuthenticate] = tokenRefused ? InvalidToken : Plain;
    }

    /// <summary>
    /// Gives a 401 that names no challenge yet the plain one, as the answer starts: whatever wrote it — an endpoint's
    /// result, the exception handler — it leaves with the header.
    /// </summary>
    /// <param name="response">The answer.</param>
    public static void Complete(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.StatusCode == StatusCodes.Status401Unauthorized && response.Headers.WWWAuthenticate.Count == 0)
        {
            response.Headers[HeaderNames.WWWAuthenticate] = Plain;
        }
    }
}
