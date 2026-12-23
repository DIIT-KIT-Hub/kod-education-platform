namespace ODC.Modules.Identity.Auth.Activation.Services;

/// <summary>
/// The cookie that binds an activation to one browser: it holds the ticket <see cref="AccountActivationService"/>
/// encrypted, and no script can read it.
/// </summary>
internal static class ActivationCookie
{
    /// <summary>
    /// The name of the cookie.
    /// </summary>
    public const string Name = "__Host-Http-odc.activation";

    /// <summary>
    /// Reads the ticket of this browser.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The protected ticket, or <see langword="null"/>.</returns>
    public static string? Read(HttpRequest request) => request.Cookies[Name];

    /// <summary>
    /// Binds the activation to this browser.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="ticket">The protected ticket.</param>
    public static void Write(HttpResponse response, string ticket) => response.Cookies.Append(Name, ticket, Attributes(AccountActivationService.TicketLifetime));

    /// <summary>
    /// Removes the cookie.
    /// </summary>
    /// <param name="response">The response.</param>
    public static void Delete(HttpResponse response) => response.Cookies.Delete(Name, Attributes(null));

    /// <summary>
    /// The cookie's attributes.
    /// </summary>
    /// <param name="maxAge">How long the browser keeps it.</param>
    /// <returns>The attributes.</returns>
    private static CookieOptions Attributes(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        MaxAge = maxAge,
    };
}
