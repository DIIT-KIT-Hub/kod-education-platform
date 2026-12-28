using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// Renews the sign-in of a browser: has its refresh token rotated (<see cref="ISignInRenewals"/>: here or at the authentication
/// server), checks what came back and gives the response its cookies. Both ways of renewing go through it, so they keep the
/// same rules: a request whose access token is over (<see cref="JwtAuthenticationHandler"/>), and the address where a browser
/// proves the key of its device.
/// </summary>
/// <remarks>
/// The new access token is read like any other, whoever issued it, and its sign-in is looked up in the database once more: no
/// process takes another one's word for who the person is or that the sign-in still stands.
/// </remarks>
/// <param name="renewals">Rotates the refresh token and issues the access token.</param>
/// <param name="refreshTokens">The refresh token store.</param>
/// <param name="cookies">The token cookies of the request.</param>
/// <param name="tokens">The access token service.</param>
/// <param name="saves">Told which sign-in the request has.</param>
/// <param name="throttle">Keeps a key this process lacks from filling the log.</param>
/// <param name="logger">The logger.</param>
public sealed partial class SignInRenewal(
    ISignInRenewals renewals,
    RefreshTokenStore refreshTokens,
    SignInCookies cookies,
    JwtTokenService tokens,
    AccountSaves saves,
    LogThrottle throttle,
    ILogger<SignInRenewal> logger)
{
    /// <summary>
    /// The kind of the log lines of new tokens this process does not accept.
    /// </summary>
    private const string UnacceptedTokens = "renewed-token-unaccepted";

    /// <summary>
    /// Renews the sign-in of a refresh token and gives the response its cookies. One that is over loses them; one that is put
    /// off or needs a proof keeps those the browser has.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="refreshToken">The refresh token from the cookie.</param>
    /// <param name="provenGeneration">What a proof of the device's key answers for (<see cref="RefreshTokenStore.RefreshAsync"/>).</param>
    /// <returns>What became of it.</returns>
    /// <exception cref="SignInUnavailableException">Nobody can tell now: the browser keeps its cookies.</exception>
    /// <exception cref="SigningKeyUnavailableException">The signing key made no signature.</exception>
    public async Task<RenewedSignIn> RenewAsync(HttpContext context, string refreshToken, int? provenGeneration)
    {
        ArgumentNullException.ThrowIfNull(context);
        var client = new SignInClient(context.Connection.RemoteIpAddress?.ToString(), context.Request.Headers.UserAgent.ToString());
        var outcome = await renewals.RenewAsync(refreshToken, provenGeneration, client, context.RequestAborted);
        var refreshed = outcome.Result;
        if (refreshed.Status is RefreshStatus.Limited or RefreshStatus.ProofRequired)
        {
            // The sign-in stands and the browser keeps its cookies.
            return new RenewedSignIn(refreshed);
        }

        if (refreshed.Status != RefreshStatus.Refreshed)
        {
            cookies.Delete(context);
            return new RenewedSignIn(refreshed);
        }

        // A refresh token that is rotated already goes to the browser with the answer whatever fails from here on, or the one
        // it has would end the sign-in as a reuse. What is decided below takes its place.
        cookies.Keep(context, refreshed);
        if (outcome.KeyUnavailable)
        {
            // The access token is signed before the rotation is saved (review R1-D01), so nothing was rotated for this
            // request and the browser tries again with the cookies it has. Only the token another request rotated a moment
            // ago comes with it (kept above), in case that request's answer was lost.
            throw new SigningKeyUnavailableException();
        }

        var signIn = refreshed.SignIn!;
        var userId = refreshed.UserId!.Value;
        var issued = await ReadAsync(outcome.AccessToken, signIn.Id, userId);

        // Asked anew: a sign-in that was ended while its token was made is over here too.
        var standing = await refreshTokens.FindStandingAsync(signIn.Id, userId, fresh: true, context.RequestAborted);
        if (standing is null)
        {
            cookies.Delete(context);
            return new RenewedSignIn(refreshed with { Status = RefreshStatus.Invalid });
        }

        saves.Authenticated(userId, signIn.Id);
        cookies.Set(context, refreshed, issued);
        return new RenewedSignIn(refreshed, standing, issued);
    }

    /// <summary>
    /// Reads the new access token as every request will read it.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="signInId">The sign-in it must belong to.</param>
    /// <param name="userId">The account it must name.</param>
    /// <returns>The token with its identity.</returns>
    /// <exception cref="SignInUnavailableException">This process does not accept it: most likely it lacks the public half of the
    /// key that signed it.</exception>
    private async Task<IssuedAccessToken> ReadAsync(string? token, Guid signInId, Guid userId)
    {
        var validated = await tokens.ValidateAccessTokenAsync(token ?? string.Empty);
        if (validated.IsValid
            && JwtTokenService.ReadSignIn(validated.ClaimsIdentity)?.Id == signInId
            && Guid.TryParse(validated.ClaimsIdentity.FindFirst(AppClaimTypes.Subject)?.Value, out var subject)
            && subject == userId)
        {
            return new IssuedAccessToken(token!, new DateTimeOffset(validated.SecurityToken.ValidTo, TimeSpan.Zero), validated.ClaimsIdentity);
        }

        if (throttle.Count(UnacceptedTokens) is { } count)
        {
            var failure = validated.Exception?.GetType().Name ?? "another sign-in";
            LogUnaccepted(failure, count);
        }

        throw new SignInUnavailableException("The new access token is not accepted by this process.");
    }

    /// <summary>
    /// Logs new tokens this process does not accept: nobody's sign-in is renewed until it does.
    /// </summary>
    /// <param name="failure">The kind of the newest failure.</param>
    /// <param name="count">Such tokens since the last line.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "A newly issued access token is not accepted here ({Failure}): check that Authentication:Jwt:VerificationKeyPaths holds the public half of the authentication server's signing key and that the clocks agree; {Count} such tokens since the last line")]
    private partial void LogUnaccepted(string failure, int count);
}
