using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// Lets a platform administrator work during a maintenance, to check the cabinet before it is opened (ADR 0011). They turn
/// it on themselves, for one sign-in and one window: the cookie, encrypted with Data Protection, names the account, the
/// sign-in and the window, and counts only beside an access token of that very sign-in that carries
/// <c>administration.all</c>. So it is worth nothing to anybody else, ends with the window and with the sign-in, and no
/// header, address or API key turns it on.
/// </summary>
/// <param name="dataProtection">Encrypts the cookie.</param>
public sealed class MaintenanceBypass(IDataProtectionProvider dataProtection)
{
    /// <summary>
    /// The name of the cookie.
    /// </summary>
    public const string CookieName = "__Host-Http-odc.maintenance";

    /// <summary>
    /// The longest life of the cookie: a sign-in lasts no longer either.
    /// </summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    /// <summary>
    /// The request item with the window the request may pass (<see cref="Guid.Empty"/>: none).
    /// </summary>
    private static readonly object WindowItem = new();

    /// <summary>
    /// Encrypts the cookie.
    /// </summary>
    private readonly ITimeLimitedDataProtector _protector = dataProtection.CreateProtector("ODC.Maintenance.Bypass.v1").ToTimeLimitedDataProtector();

    /// <summary>
    /// Turns the bypass off in the browser of a request.
    /// </summary>
    /// <param name="context">The request.</param>
    public static void End(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.Cookies.Delete(CookieName, Attributes());
        context.Items[WindowItem] = Guid.Empty;
    }

    /// <summary>
    /// Turns the bypass on for the account and the sign-in of a request.
    /// </summary>
    /// <param name="context">The request, signed in with a browser.</param>
    /// <param name="windowId">The window it is for.</param>
    public void Begin(HttpContext context, Guid windowId)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Describe(context, windowId) is not { } value)
        {
            throw new InvalidOperationException("The bypass of a maintenance belongs to a sign-in of a browser; this request has none.");
        }

        var cookie = Attributes();
        cookie.MaxAge = Lifetime;
        context.Response.Cookies.Append(CookieName, _protector.Protect(value, Lifetime), cookie);
        context.Items[WindowItem] = windowId;
    }

    /// <summary>
    /// Tells whether a request passes the gate of a maintenance. The answer is worked out once per request and kept: the gate
    /// asks while the identity still has the permissions of the token, which <c>OrganizationMiddleware</c> then replaces with
    /// those of the chosen organization.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="snapshot">The maintenance as the process knows it.</param>
    /// <returns><see langword="true"/> when the bypass of this sign-in is on for the open window.</returns>
    public bool IsOn(HttpContext context, MaintenanceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.WindowId is not { } window)
        {
            return false;
        }

        if (context.Items.TryGetValue(WindowItem, out var kept) && kept is Guid known)
        {
            return known == window;
        }

        var on = Opens(context, window);
        context.Items[WindowItem] = on ? window : Guid.Empty;
        return on;
    }

    /// <summary>
    /// The attributes of the cookie; it is deleted with the same ones it was written with.
    /// </summary>
    /// <returns>The attributes.</returns>
    private static CookieOptions Attributes() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };

    /// <summary>
    /// What the cookie of a request must say.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="window">The window.</param>
    /// <returns>The account, the sign-in and the window, or <see langword="null"/> without a sign-in of a browser (an API key
    /// and a provisioning connection have none).</returns>
    private static string? Describe(HttpContext context, Guid window)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true || user.ApiKeyId is not null || user.UserId is not { } account || user.SignInId is not { } signIn)
        {
            return null;
        }

        return string.Join('|', account.ToString("N"), signIn.ToString("N"), window.ToString("N"));
    }

    /// <summary>
    /// Checks the cookie and the permission of a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="window">The open window.</param>
    /// <returns>Whether the bypass is on.</returns>
    private bool Opens(HttpContext context, Guid window)
    {
        if (context.Request.Cookies[CookieName] is not { Length: > 0 } cookie
            || Describe(context, window) is not { } expected
            || !context.User.HasPermission(Permissions.Administration.AllOrganizations))
        {
            return false;
        }

        try
        {
            return string.Equals(_protector.Unprotect(cookie), expected, StringComparison.Ordinal);
        }
        catch (CryptographicException)
        {
            // Expired, or not written by this cabinet: no bypass. Anybody can send one, so the log is told nothing.
            return false;
        }
    }
}
