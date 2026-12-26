using System.Net;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// What the tests do with the sign-in cookies of a browser, as somebody at its developer tools (or with a copy of its
/// profile) could.
/// </summary>
internal static class BrowserCookies
{
    /// <summary>
    /// The address the cookies belong to.
    /// </summary>
    private static readonly Uri Site = new("https://localhost");

    /// <summary>
    /// The value of a cookie.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="name">The name of the cookie (<see cref="JwtDefaults"/>).</param>
    /// <returns>The value, or <see langword="null"/> when the browser has none.</returns>
    public static string? CookieValue(this ApiClient client, string name)
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.Cookies.GetCookies(Site)[name]?.Value;
    }

    /// <summary>
    /// The sign-in cookies of a browser, to compare them later.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <returns>The access and the refresh cookie.</returns>
    public static (string? Access, string? Refresh) SignInCookies(this ApiClient client)
        => (client.CookieValue(JwtDefaults.AccessTokenCookie), client.CookieValue(JwtDefaults.RefreshTokenCookie));

    /// <summary>
    /// Removes the access cookie, as when its life is over: the next request renews the sign-in.
    /// </summary>
    /// <param name="client">The browser.</param>
    public static void ForgetAccessToken(this ApiClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (client.Cookies.GetCookies(Site)[JwtDefaults.AccessTokenCookie] is { } cookie)
        {
            cookie.Expired = true;
        }
    }

    /// <summary>
    /// Puts sign-in cookies into a browser.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="cookies">The cookies; one without a value is left out.</param>
    public static void TakeSignInCookies(this ApiClient client, (string? Access, string? Refresh) cookies)
    {
        ArgumentNullException.ThrowIfNull(client);
        Put(client, JwtDefaults.AccessTokenCookie, cookies.Access);
        Put(client, JwtDefaults.RefreshTokenCookie, cookies.Refresh);
    }

    /// <summary>
    /// Puts a cookie into a browser.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="name">Its name.</param>
    /// <param name="value">Its value, or <see langword="null"/> for none.</param>
    private static void Put(ApiClient client, string name, string? value)
    {
        if (value is not null)
        {
            client.Cookies.Add(Site, new Cookie(name, value, "/") { Secure = true, HttpOnly = true });
        }
    }
}
