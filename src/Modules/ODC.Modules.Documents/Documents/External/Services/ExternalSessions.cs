using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// The cookie of a person who signs without an account: encrypted, unreadable to scripts, never sent from another site, half
/// an hour long and renewed while they work, four hours at most. It lives beside the cabinet's sign-in cookies and touches
/// none of them.
/// </summary>
/// <param name="dataProtection">Encrypts the cookie.</param>
/// <param name="time">The clock.</param>
internal sealed class ExternalSessions(IDataProtectionProvider dataProtection, TimeProvider time)
{
    /// <summary>
    /// The name of the cookie.
    /// </summary>
    public const string CookieName = "__Host-Http-odc.ext";

    /// <summary>
    /// The purpose of its encryption.
    /// </summary>
    public const string Purpose = "ODC.Documents.ExternalSession.v1";

    /// <summary>
    /// Where the request keeps the session it came with.
    /// </summary>
    private const string SessionItem = "odc.external-session";

    /// <summary>
    /// Marks a response whose cookie the endpoint wrote itself.
    /// </summary>
    private const string WrittenItem = "odc.external-session.written";

    /// <summary>
    /// How often the cookie is written again.
    /// </summary>
    private static readonly TimeSpan RenewalStep = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Encrypts the cookie.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Gets how long a visit lasts without a request.
    /// </summary>
    public static TimeSpan IdleLifetime { get; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Gets how long a visit lasts at most.
    /// </summary>
    public static TimeSpan LongestLifetime { get; } = TimeSpan.FromHours(4);

    /// <summary>
    /// The session the request was authenticated with.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The session, or <see langword="null"/>.</returns>
    public static ExternalSession? Of(HttpContext? context) => context?.Items[SessionItem] as ExternalSession;

    /// <summary>
    /// Ends the visit in this browser.
    /// </summary>
    /// <param name="context">The request.</param>
    public static void Delete(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Items[WrittenItem] = true;
        context.Response.Cookies.Delete(CookieName, Attributes(null));
    }

    /// <summary>
    /// Begins a visit.
    /// </summary>
    /// <param name="organizationId">The organization that invited.</param>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="codeHash">The hash of the code.</param>
    /// <returns>The session.</returns>
    public ExternalSession Begin(Guid organizationId, Guid invitationId, string codeHash)
    {
        var now = time.GetUtcNow();
        return new ExternalSession(organizationId, invitationId, codeHash, null, now, now);
    }

    /// <summary>
    /// Reads the cookie of a request, and has it written again as the answer begins while the person works.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The session in force, or <see langword="null"/>.</returns>
    public ExternalSession? Read(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.Cookies[CookieName] is not { Length: > 0 } cookie || Unprotect(cookie) is not { } session)
        {
            return null;
        }

        var now = time.GetUtcNow();
        if (session.SeenAt + IdleLifetime <= now || session.StartedAt + LongestLifetime <= now)
        {
            return null;
        }

        context.Items[SessionItem] = session;
        if (now - session.SeenAt >= RenewalStep)
        {
            context.Response.OnStarting(() =>
            {
                if (!context.Items.ContainsKey(WrittenItem))
                {
                    Write(context, session with { SeenAt = now });
                }

                return Task.CompletedTask;
            });
        }

        return session;
    }

    /// <summary>
    /// Writes the cookie.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="session">The session.</param>
    public void Write(HttpContext context, ExternalSession session)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Items[WrittenItem] = true;
        context.Response.Cookies.Append(CookieName, _protector.Protect(JsonSerializer.Serialize(session)), Attributes(IdleLifetime));
    }

    /// <summary>
    /// The attributes of the cookie.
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

    /// <summary>
    /// Decrypts a cookie.
    /// </summary>
    /// <param name="cookie">The value.</param>
    /// <returns>The session, or <see langword="null"/> for a value the cabinet did not write.</returns>
    private ExternalSession? Unprotect(string cookie)
    {
        try
        {
            return JsonSerializer.Deserialize<ExternalSession>(_protector.Unprotect(cookie));
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }
}
