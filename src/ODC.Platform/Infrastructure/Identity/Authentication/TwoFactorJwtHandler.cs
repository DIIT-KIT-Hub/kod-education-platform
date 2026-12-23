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
/// <remarks>
/// Every token is single-use (review I1, <see cref="TwoFactorRedemptions"/>): ending the pending sign-in — Identity does
/// it right before it issues the session of a completed one, and a sign-out does it too — redeems the token, and a
/// redeemed token is never accepted again. A database that cannot record it fails the request before any session is
/// issued. Replacing the token (an authenticator key added to the pending sign-in) redeems nothing: the browser's next
/// request already carries the new one, and parallel requests of the same page keep working.
/// </remarks>
/// <param name="options">The scheme options.</param>
/// <param name="logger">The logger factory.</param>
/// <param name="encoder">The URL encoder.</param>
/// <param name="tokens">The token service.</param>
/// <param name="cookies">The encryption of the cookie.</param>
/// <param name="redemptions">The uses of the tokens.</param>
public sealed class TwoFactorJwtHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    JwtTokenService tokens,
    TokenCookies cookies,
    TwoFactorRedemptions redemptions) : SignInAuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>
    /// The item of the request that holds the security stamp of the account the password was just checked on.
    /// </summary>
    internal const string StampItem = ".odc.pending-stamp";

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (await ReadCookieAsync() is not { } validated)
        {
            return AuthenticateResult.NoResult();
        }

        if (!validated.IsValid || JwtTokenService.ReadPendingToken(validated.ClaimsIdentity) is not { } pending
            || await redemptions.IsRedeemedAsync(pending.Id, Context.RequestAborted))
        {
            DeleteCookie();
            return AuthenticateResult.Fail("The second-factor token is not valid or was used.");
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
        // goes into a token (Identity's own claim of it is left out and restored when the token is read). The stamp is the
        // one the replaced token was bound to, or that of the account the password was just checked on; it is not read
        // again here (review R1-Z01): a reset in between would bind the former password's sign-in to the new stamp.
        var users = Context.RequestServices.GetRequiredService<UserManager<Shared.Domain.Users.User>>();
        var stampType = Context.RequestServices.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.SecurityStampClaimType;
        var fingerprint = user.FindFirstValue(AppClaimTypes.PendingStamp);
        if (fingerprint is null)
        {
            var bound = user.FindFirstValue(stampType) ?? Context.Items[StampItem] as string;
            if (bound is null && user.FindFirstValue(ClaimTypes.Name) is { } id)
            {
                bound = (await users.FindByIdAsync(id))?.SecurityStamp;
            }

            fingerprint = JwtTokenService.StampFingerprint(bound);
        }

        Claim[] stamp = [new(AppClaimTypes.PendingStamp, fingerprint)];
        var claims = user.Claims.Where(c => c.Type != AppClaimTypes.PendingStamp && c.Type != stampType).Concat(stamp);
        var (token, expires) = tokens.IssueTwoFactor(claims, TimeProvider.GetUtcNow());
        Response.Cookies.Append(JwtDefaults.TwoFactorCookie, cookies.Protect(JwtDefaults.TwoFactorCookie, token), CookieOptions(expires));
    }

    /// <inheritdoc />
    protected override async Task HandleSignOutAsync(AuthenticationProperties? properties)
    {
        // Identity ends the pending sign-in right before it issues the session of the completed one: the token is
        // redeemed first, and a failure to record it fails the request before the session exists. A request that held
        // the token to complete the sign-in must be the one that redeems it (a hold whose lease ran out while another
        // request completed the same sign-in, or a token that expired since it was held): otherwise no second session is
        // issued. The sign-in answers that there is no pending sign-in (review R1-Q05: the plain exception answered 500).
        if (await RedeemCurrentAsync() is not true && TwoFactorRedemptions.IsRequired(Context))
        {
            throw new PendingSignInTakenException();
        }

        DeleteCookie();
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
    /// Validates the token of the request's cookie.
    /// </summary>
    /// <returns>The validation, or <see langword="null"/> without a readable cookie.</returns>
    private async Task<Microsoft.IdentityModel.Tokens.TokenValidationResult?> ReadCookieAsync()
        => cookies.Unprotect(JwtDefaults.TwoFactorCookie, Request.Cookies[JwtDefaults.TwoFactorCookie]) is { Length: > 0 } token ? await tokens.ValidateTwoFactorTokenAsync(token) : null;

    /// <summary>
    /// Redeems the valid token of the request's cookie, if there is one.
    /// </summary>
    /// <returns>Whether this request redeemed it, or <see langword="null"/> without a valid token.</returns>
    private async Task<bool?> RedeemCurrentAsync()
    {
        if (await ReadCookieAsync() is { IsValid: true } validated && JwtTokenService.ReadPendingToken(validated.ClaimsIdentity) is { } pending)
        {
            return await redemptions.RedeemAsync(pending.Id, pending.ExpiresAt, CancellationToken.None);
        }

        return null;
    }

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
