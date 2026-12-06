using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// Keeps a sign-in that passed the password step until the second factor is entered, as a short-lived <c>2fa+jwt</c>
/// token in a <c>SameSite=Strict</c> cookie. Registered under <see cref="IdentityConstants.TwoFactorUserIdScheme"/>, the
/// scheme <see cref="SignInManager{TUser}"/> uses between the two steps.
/// </summary>
/// <param name="options">The scheme options.</param>
/// <param name="logger">The logger factory.</param>
/// <param name="encoder">The URL encoder.</param>
/// <param name="tokens">The token service.</param>
public sealed class TwoFactorJwtHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    JwtTokenService tokens) : SignInAuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Cookies[JwtDefaults.TwoFactorCookie] is not { Length: > 0 } token)
        {
            return AuthenticateResult.NoResult();
        }

        var validated = await tokens.ValidateTwoFactorTokenAsync(token);
        if (!validated.IsValid)
        {
            DeleteCookie();
            return AuthenticateResult.Fail("The second-factor token is not valid.");
        }

        // Identity (since .NET 11) checks the pending sign-in's security stamp claim. The token carries only the stamp's
        // fingerprint, so the current stamp is put back here, and only while the fingerprint still matches it.
        var identity = validated.ClaimsIdentity;
        var stampType = Context.RequestServices.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.SecurityStampClaimType;
        var users = Context.RequestServices.GetRequiredService<UserManager<Shared.Domain.Users.User>>();
        if (identity.FindFirst(ClaimTypes.Name)?.Value is { } id
            && await users.FindByIdAsync(id) is { } account
            && identity.FindFirst(AppClaimTypes.PendingStamp)?.Value == JwtTokenService.StampFingerprint(account.SecurityStamp)
            && identity.FindFirst(stampType) is null
            && account.SecurityStamp is { } current)
        {
            identity.AddClaim(new Claim(stampType, current));
        }

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    /// <inheritdoc />
    protected override async Task HandleSignInAsync(ClaimsPrincipal user, AuthenticationProperties? properties)
    {
        ArgumentNullException.ThrowIfNull(user);

        // The pending sign-in is bound to the account's security stamp (as its fingerprint): a password reset, a block or
        // "end all sessions" before the second factor is entered ends it like any other sign-in. The stamp itself never
        // goes into a token (Identity's own claim of it is left out and restored when the token is read).
        var users = Context.RequestServices.GetRequiredService<UserManager<Shared.Domain.Users.User>>();
        var stampType = Context.RequestServices.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.SecurityStampClaimType;
        var account = user.FindFirstValue(ClaimTypes.Name) is { } id ? await users.FindByIdAsync(id) : null;
        Claim[] stamp = [new(AppClaimTypes.PendingStamp, JwtTokenService.StampFingerprint(account?.SecurityStamp))];
        var claims = user.Claims.Where(c => c.Type != AppClaimTypes.PendingStamp && c.Type != stampType).Concat(stamp);
        var (token, expires) = tokens.IssueTwoFactor(claims, TimeProvider.GetUtcNow());
        Response.Cookies.Append(JwtDefaults.TwoFactorCookie, token, CookieOptions(expires));
    }

    /// <inheritdoc />
    protected override Task HandleSignOutAsync(AuthenticationProperties? properties)
    {
        DeleteCookie();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Builds the attributes of the cookie: it is sent only by the cabinet's own pages.
    /// </summary>
    /// <param name="expires">The expiry.</param>
    /// <returns>The cookie options.</returns>
    private static CookieOptions CookieOptions(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        Expires = expires,
    };

    /// <summary>
    /// Removes the cookie.
    /// </summary>
    private void DeleteCookie()
    {
        if (!Response.HasStarted)
        {
            Response.Cookies.Delete(JwtDefaults.TwoFactorCookie, CookieOptions(null));
        }
    }
}
