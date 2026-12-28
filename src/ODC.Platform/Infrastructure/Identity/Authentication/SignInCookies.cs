using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// The token cookies of a request: reads them and decides what the response writes. The last decision of the request wins,
/// and it is written as the response starts, whatever answers the request — an exception's answer too, whose handler clears
/// the headers written before it (JWT-05). One instance serves the request, so the authentication and the renewal of a bound
/// sign-in decide about the same cookies.
/// </summary>
/// <remarks>
/// <para>
/// The refresh cookie of a persistent sign-in lasts until the sign-in's absolute lifetime ends; otherwise it is a cookie of
/// the browser session, so closing the browser signs out.
/// </para>
/// <para>
/// The access cookie expires in the browser before its token does (<see cref="DeviceBindingOptions.CookieMargin"/>), in every
/// sign-in: a browser that holds a device key renews when the cookie is gone, so it must be gone while the token is still
/// good, and never outlive it. Its life is given in seconds (<c>Max-Age</c>), so the clock of the person's computer does not
/// matter.
/// </para>
/// </remarks>
/// <param name="cookies">The encryption of the cookies.</param>
/// <param name="refreshTokens">The refresh token store.</param>
/// <param name="challenges">The challenges of the device keys.</param>
/// <param name="binding">The settings of the binding.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed partial class SignInCookies(
    TokenCookies cookies,
    RefreshTokenStore refreshTokens,
    DeviceChallenges challenges,
    IOptions<DeviceBindingOptions> binding,
    TimeProvider timeProvider,
    ILogger<SignInCookies> logger)
{
    /// <summary>
    /// The shortest life of an access cookie.
    /// </summary>
    private static readonly TimeSpan ShortestLife = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The cookies the response will carry, or <see langword="null"/> while it keeps those of the browser.
    /// </summary>
    private PendingCookies? _pending;

    /// <summary>
    /// Reads the token of a cookie of the request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="name">The name of the cookie (<see cref="JwtDefaults"/>).</param>
    /// <returns>The token, or <see langword="null"/> without a readable cookie.</returns>
    public string? Read(HttpContext context, string name)
    {
        ArgumentNullException.ThrowIfNull(context);
        return cookies.Unprotect(name, context.Request.Cookies[name]);
    }

    /// <summary>
    /// Gives the response the tokens of a sign-in.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="family">The refresh token family (its current token, when it changed, and its end).</param>
    /// <param name="access">The access token.</param>
    /// <param name="begins">Whether the sign-in begins with this response.</param>
    public void Set(HttpContext context, RefreshResult family, IssuedAccessToken access, bool begins = false)
    {
        ArgumentNullException.ThrowIfNull(family);

        // A continuation changes no refresh token: one this very request rotated before still has to reach the browser, and
        // a sign-in this request began is still a new one.
        var earlier = _pending?.Family?.SignIn!.Id == family.SignIn!.Id ? _pending : null;
        Decide(context, new PendingCookies(family with { Token = family.Token ?? earlier?.Family!.Token }, access, begins || earlier is { Begins: true }));
    }

    /// <summary>
    /// Has the response carry only the refresh token of a renewed sign-in, whatever becomes of the rest of the request: the
    /// rotation is saved already, and a browser left with the token before it would present that one again after the reuse
    /// interval and lose its sign-in as a copied one. So it is for a new access token this process cannot check, for a check
    /// that fails after the rotation, and for a request answered with the token another one rotated a moment ago whose own
    /// access token could not be signed (<see cref="SigningKeyUnavailableException"/>; a renewal that rotates signs first,
    /// review R1-D01, so it has no token to keep then and this does nothing).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="family">The renewed sign-in with its new refresh token.</param>
    public void Keep(HttpContext context, RefreshResult family)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(family);
        if (family.Token is not null && !context.Response.HasStarted)
        {
            Decide(context, new PendingCookies(family, null, Begins: false));
        }
    }

    /// <summary>
    /// Removes only the access cookie: the token no longer tells how the person is, and this process issues no other. The
    /// sign-in stands, so the next request — or, of a sign-in bound to its device, the browser itself with its proof — brings a
    /// new one. A refresh token this request rotated still reaches the browser.
    /// </summary>
    /// <param name="context">The request.</param>
    public void DropAccess(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Cookies this request already decided to remove stay removed, both of them.
        if (!context.Response.HasStarted && _pending is not { Family: null })
        {
            Decide(context, new PendingCookies(_pending?.Family, null, Begins: false, DropsAccess: true));
        }
    }

    /// <summary>
    /// Removes both token cookies.
    /// </summary>
    /// <param name="context">The request.</param>
    public void Delete(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Response.HasStarted)
        {
            Decide(context, new PendingCookies(null, null, Begins: false));
        }
    }

    /// <summary>
    /// Builds the attributes of the token cookies.
    /// </summary>
    /// <returns>The cookie options, of a browser session cookie.</returns>
    private static CookieOptions CreateOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };

    /// <summary>
    /// Logs that the cookies of a response were written without knowing whether the sign-in still stands.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Whether the sign-in still stands could not be checked before its cookies were written")]
    private static partial void LogStandingUnknown(ILogger logger, Exception exception);

    /// <summary>
    /// Remembers what the cookies of the response will be; the first decision registers their writing.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="decision">The decision.</param>
    private void Decide(HttpContext context, PendingCookies decision)
    {
        if (_pending is null)
        {
            context.Response.OnStarting(() => WriteAsync(context.Response));
        }

        _pending = decision;
    }

    /// <summary>
    /// Writes the decided cookies as the response starts. Tokens of a sign-in that ended while the request ran (its own
    /// change ended it, or somebody else's) are not written: the browser keeps cookies that are good for nothing.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>A task that completes when they are written.</returns>
    private async Task WriteAsync(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        if (_pending is { DropsAccess: true })
        {
            response.Cookies.Delete(JwtDefaults.AccessTokenCookie, CreateOptions());
        }

        if (_pending is not { Family: { } family })
        {
            if (_pending is not { DropsAccess: true })
            {
                response.Cookies.Delete(JwtDefaults.AccessTokenCookie, CreateOptions());
                response.Cookies.Delete(JwtDefaults.RefreshTokenCookie, CreateOptions());
            }

            return;
        }

        try
        {
            if (await refreshTokens.FindStandingAsync(family.SignIn!.Id, family.UserId!.Value, fresh: true, CancellationToken.None) is null)
            {
                return;
            }
        }
        catch (Exception exception) when (exception is System.Data.Common.DbException or InvalidOperationException or TimeoutException)
        {
            // The tokens of an ended sign-in open nothing, while a rotated one that is lost ends a sign-in that stands.
            LogStandingUnknown(logger, exception);
        }

        if (_pending.Access is { } access)
        {
            var accessOptions = CreateOptions();
            accessOptions.MaxAge = LifeOf(access);
            response.Cookies.Append(JwtDefaults.AccessTokenCookie, cookies.Protect(JwtDefaults.AccessTokenCookie, access.Token), accessOptions);
        }

        if (family.Token is { } refreshToken)
        {
            var refreshOptions = CreateOptions();
            refreshOptions.Expires = family.SignIn!.IsPersistent ? family.EndsAt : null;
            response.Cookies.Append(JwtDefaults.RefreshTokenCookie, cookies.Protect(JwtDefaults.RefreshTokenCookie, refreshToken), refreshOptions);
        }

        if (_pending.Begins && binding.Value.Enabled)
        {
            DeviceHeaders.WriteRegistration(response, challenges.Issue(DeviceChallengeKind.Registration, family.SignIn!.Id, family.Generation));
        }
    }

    /// <summary>
    /// How long the browser keeps an access token: until <see cref="DeviceBindingOptions.CookieMargin"/> before its end, and
    /// at least half of what it has left.
    /// </summary>
    /// <param name="access">The access token.</param>
    /// <returns>The life of its cookie.</returns>
    private TimeSpan LifeOf(IssuedAccessToken access)
    {
        var left = access.ExpiresAt - timeProvider.GetUtcNow();
        var margin = binding.Value.CookieMargin < left / 2 ? binding.Value.CookieMargin : left / 2;
        var life = left - margin;
        return life > ShortestLife ? life : ShortestLife;
    }
}
