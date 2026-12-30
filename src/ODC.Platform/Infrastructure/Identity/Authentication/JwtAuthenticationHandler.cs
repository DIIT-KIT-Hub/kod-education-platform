using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// Authenticates the cabinet with JWT access tokens and rotating refresh tokens, both kept encrypted
/// (<see cref="TokenCookies"/>) in <c>__Host-</c> cookies that are <c>HttpOnly</c>, <c>Secure</c> and
/// <c>SameSite=Strict</c> (scripts cannot read them and no other site sends them, per the IETF "OAuth 2.0 for Browser-Based Applications"), so the REST API, file downloads and the SignalR hub all
/// carry them without any script. The client's page is served without a sign-in, and every request it makes is the
/// cabinet's own, so a link from another site still opens its page signed in; only an address of the API or of an image
/// opened straight from another site answers 401.
/// Unauthenticated requests get 401 and forbidden ones 403: the client application handles sign-in itself.
/// <list type="bullet">
/// <item>A valid access token (5 minutes) authenticates the request while its sign-in stands: a changing request asks the
/// database, a read what this server learned within a few seconds (<see cref="SignInStandings"/>). The same answer names
/// the person, whom the token does not.</item>
/// <item>When it has expired, the refresh token is rotated (RFC 9700 §4.14.2): the user is read again, so a blocked
/// account or a new security stamp ends the sign-in, and the permissions are fresh. A rotated token that comes back
/// revokes the whole sign-in; one that comes from another browser or network is told to the owner.
/// A sign-in that renews too often is answered 429 before anything else reads the request (<see cref="HandleRequestAsync"/>,
/// review PIPE-03) and goes on afterwards.</item>
/// <item>A sign-in bound to the key of its device (W3C Device Bound Session Credentials) is renewed here only until its
/// browser has renewed it with the key once: from then on the refresh cookie alone renews nothing (<see cref="SignInRenewal"/>
/// at the address that takes the proof). Such a request is a stranger's, and the sign-in goes on: its browser never sends
/// one, except when it says itself that it could not renew, which is answered 503.</item>
/// <item>Beside an authentication server (<c>Hosting:Role=Web</c>) this process holds no signing key: that server renews the
/// sign-in (<see cref="ISignInRenewals"/>). While it gives no answer nobody is signed out: a request that needs a renewal is
/// answered 503 <c>sign_in_unavailable</c> and its browser keeps the cookies. A change that would issue the tokens again takes
/// the access cookie back instead, so the next request has them renewed.</item>
/// <item>A request that matched no endpoint reads no cookie and renews nothing.</item>
/// <item>The cookies are written as the response starts, whatever answers the request — an exception's answer too, whose
/// handler clears the headers written before it: the browser would keep a refresh token that was rotated already and the
/// next request would end the sign-in as a reuse. A sign-in that ended while the request ran gets no cookies.</item>
/// <item><see cref="SignInManager{TUser}"/> signs in through this handler; signing out revokes the refresh token family.</item>
/// </list>
/// </summary>
/// <remarks>
/// <para>
/// Nothing this handler issues outlives an administrator's reset, block or "end all sessions" that came before it (review
/// R1-Z01: a request that had read the account again after such a change took its new security stamp for its own, and the
/// session it issued or continued survived the change that was to end it). A session is issued in two ways.
/// </para>
/// <para>
/// <b>A new sign-in</b> (<see cref="SignInManager{TUser}.SignInWithClaimsAsync(TUser, bool, IEnumerable{Claim})"/>; only the
/// second step of the sign-in calls it: an authenticator code, a recovery code, the enrolment). Its principal carries the
/// stamp the pending sign-in was bound to — the flow refuses when the account has another one, and the enrolment goes on
/// with the stamp its own change set — and <see cref="RefreshTokenStore.CreateAsync"/> starts the family only while the
/// account still has exactly that stamp (<see cref="SignInRefusedException"/> otherwise).
/// </para>
/// <para>
/// <b>A continuation</b> (<see cref="SignInManager{TUser}.RefreshSignInAsync"/>; the password, the language, the photo, the
/// profile, "sign out on other devices" — changing requests all, so each was authenticated against the database): the
/// family is bound to the account's stamp only when that is the stamp the request was authenticated under or one its own
/// change set on top of it (<see cref="AccountSaves.OwnsStamp"/>), by one conditional statement
/// (<see cref="RefreshTokenStore.RebindAsync"/>). A family already bound to the account's stamp goes on as well: the
/// person's own change bound it in its own transaction (<see cref="AccountSaves.SaveOwnAsync"/>, review R1-A03), this
/// request's or a parallel one of the same browser; an administrator's change binds no family. When neither holds nothing
/// is issued and no new family ever begins: the browser keeps the cookies it has, which a sign-in that was ended can renew
/// no more.
/// </para>
/// <para>
/// A continuation of a sign-in that renews only with the key of its device prolongs no access token: the new one ends when
/// the presented one does. Otherwise a stolen access cookie would renew itself by changing the language every few minutes,
/// and never need the key.
/// </para>
/// <para>
/// A signing key that makes no signature (<see cref="SigningKeyUnavailableException"/>: hardware that is busy or does not
/// answer) ends no sign-in and undoes no change (reviews R1-D01, R1-D02). A renewal signs before it rotates, so it answers
/// 503 <c>signing_unavailable</c> with the browser's cookies as they were. A new sign-in is taken back and answered 503, and
/// the one the browser had stands. A continuation — its change is saved — is answered as usual without new tokens: the
/// access cookie goes, and the next request has a token issued.
/// </para>
/// </remarks>
/// <param name="options">The scheme options.</param>
/// <param name="logger">The logger factory.</param>
/// <param name="encoder">The URL encoder.</param>
/// <param name="tokens">The access token service.</param>
/// <param name="cookies">The token cookies of the request.</param>
/// <param name="renewal">Renews a sign-in whose access token is over.</param>
/// <param name="refreshTokens">The refresh token store.</param>
/// <param name="identityOptions">The Identity options (claim types).</param>
/// <param name="saves">The security stamps this request's own changes set; told which sign-in the request has.</param>
/// <param name="throttle">Keeps rejected tokens from filling the log.</param>
public sealed partial class JwtAuthenticationHandler(
    IOptionsMonitor<JwtAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    JwtTokenService tokens,
    SignInCookies cookies,
    SignInRenewal renewal,
    RefreshTokenStore refreshTokens,
    IOptions<IdentityOptions> identityOptions,
    AccountSaves saves,
    LogThrottle throttle) : SignInAuthenticationHandler<JwtAuthenticationOptions>(options, logger, encoder), IAuthenticationRequestHandler
{
    /// <summary>
    /// The parameter of a new sign-in with the moment the account first signed in on this device (<see cref="FreshSignIns"/>).
    /// </summary>
    public const string DeviceSinceParameter = ".odc.device-since";

    /// <summary>
    /// Marks authentication properties that come from this handler: a sign-in with them continues the same sign-in
    /// (<see cref="SignInManager{TUser}.RefreshSignInAsync"/>) instead of starting a new one.
    /// </summary>
    private const string ContinuationItem = ".odc.continues";

    /// <summary>
    /// The kind of the log lines of rejected access tokens.
    /// </summary>
    private const string RejectedTokens = "jwt-rejected";

    /// <summary>
    /// The kind of the log lines of bound sign-ins presented without their access token.
    /// </summary>
    private const string UnprovenSignIns = "device-proof-missing";

    /// <summary>
    /// When a browser that could not renew tries again.
    /// </summary>
    private static readonly TimeSpan SkippedPause = TimeSpan.FromSeconds(5);

    /// <summary>
    /// When to try again while the authentication server gives no answer.
    /// </summary>
    private static readonly TimeSpan UnavailablePause = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The security stamp the request was authenticated under, when the database was asked (a changing request, a renewed
    /// sign-in); a read authenticated by its access token alone continues nothing.
    /// </summary>
    private string? _authenticatedStamp;

    /// <summary>
    /// Whether the browser presented a token of a sign-in that is over: the 401 of this request tells it to forget what it
    /// kept (review JWT-N3).
    /// </summary>
    private bool _signInEnded;

    /// <summary>
    /// When to try again, when the sign-in of the request renewed its tokens too often.
    /// </summary>
    private TimeSpan? _pause;

    /// <summary>
    /// Whether the browser said that it could not renew a sign-in only the key of its device renews.
    /// </summary>
    private bool _renewalSkipped;

    /// <summary>
    /// Whether the sign-in had to be renewed and the authentication server gave no answer.
    /// </summary>
    private bool _unavailable;

    /// <summary>
    /// Gets a value indicating whether the response can still carry new cookies (not after the response started, and not
    /// on a WebSocket upgrade, whose 101 response browsers may not take cookies from). A refresh token is rotated only
    /// when the answer can carry its successor; an answer the network loses is what the reuse interval is for
    /// (<see cref="JwtOptions.RefreshTokenReuseInterval"/>).
    /// </summary>
    private bool CanIssueCookies => !Response.HasStarted && !Context.WebSockets.IsWebSocketRequest;

    /// <summary>
    /// Answers a request whose sign-in renews its tokens too often, or whose browser could not renew it, or whose
    /// authentication server gave no answer, before the pipeline
    /// goes on: served as a stranger's it would tell the client that the person is signed out. The authentication middleware asks this first; the result of
    /// the authentication is kept for the rest of the request.
    /// </summary>
    /// <returns>Whether the request was answered.</returns>
    public async Task<bool> HandleRequestAsync()
    {
        await HandleAuthenticateOnceAsync();
        if (_unavailable)
        {
            RetryAfter.Write(Response, UnavailablePause);
            await TypedResults.Problem(
                detail: Texts.T("Сервер входу зараз не відповідає. Спробуйте ще раз за кілька секунд: входити знову не потрібно."),
                statusCode: StatusCodes.Status503ServiceUnavailable,
                extensions: new Dictionary<string, object?> { ["code"] = "sign_in_unavailable" }).ExecuteAsync(Context);
            return true;
        }

        if (_renewalSkipped)
        {
            RetryAfter.Write(Response, SkippedPause);
            await TypedResults.Problem(
                detail: Texts.T("Браузер не зміг продовжити Ваш сеанс. Спробуйте ще раз за кілька секунд."),
                statusCode: StatusCodes.Status503ServiceUnavailable,
                extensions: new Dictionary<string, object?> { ["code"] = "session_renewal_skipped" }).ExecuteAsync(Context);
            return true;
        }

        if (_pause is not { } pause)
        {
            return false;
        }

        RetryAfter.Write(Response, pause);
        await TypedResults.Problem(
            detail: Texts.T("Забагато запитів. Спробуйте трохи пізніше."),
            statusCode: StatusCodes.Status429TooManyRequests,
            extensions: new Dictionary<string, object?> { ["code"] = "too_many_requests" }).ExecuteAsync(Context);
        return true;
    }

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // A request with an API key is authenticated by the key alone: its cookies are neither read nor renewed. The scheme
        // forwards such requests to the key's one, but the middleware asks this handler first (HandleRequestAsync).
        // So is one with the token of a provisioning connection.
        if (ApiKeyDefaults.IsPresented(Request) || ScimDefaults.IsPresented(Request))
        {
            return AuthenticateResult.NoResult();
        }

        // The client's page, its files and the health words answer everybody alike: no token is read or renewed for them, nor
        // for an address nothing answers at (GET /x.png: review PIPE-03). The routing runs before the authentication.
        if (Context.GetEndpoint() is not { } endpoint || endpoint.Metadata.GetMetadata<WithoutSignInAttribute>() is not null)
        {
            return AuthenticateResult.NoResult();
        }

        // An address for programs knows API keys alone: the cookies a browser sends with it count for nothing.
        // So does the signing without an account, which has a cookie of its own, and SCIM, which knows its tokens alone.
        if (endpoint.Metadata.GetMetadata<ApiKeyOnlyAttribute>() is not null
            || endpoint.Metadata.GetMetadata<ExternalSignerAttribute>() is not null
            || endpoint.Metadata.GetMetadata<ScimAttribute>() is not null)
        {
            return AuthenticateResult.NoResult();
        }

        var accessToken = cookies.Read(Context, JwtDefaults.AccessTokenCookie);
        var refreshToken = cookies.Read(Context, JwtDefaults.RefreshTokenCookie);
        TokenValidationResult? late = null;
        if (!string.IsNullOrEmpty(accessToken))
        {
            var validated = await tokens.ValidateAccessTokenAsync(accessToken);
            if (validated.IsValid && JwtTokenService.ReadSignIn(validated.ClaimsIdentity) is { } signIn)
            {
                // A token past its expiry but within the clock skew is renewed when this response can carry the new
                // cookies: a SignalR connection opened with it would be closed at once (its expiry has passed) and
                // reconnect with the same token until the skew ran out.
                var expires = new DateTimeOffset(validated.SecurityToken.ValidTo, TimeSpan.Zero);
                var renew = expires <= TimeProvider.GetUtcNow() && !string.IsNullOrEmpty(refreshToken) && CanIssueCookies;

                if (!renew)
                {
                    return await AcceptAsync(validated, signIn, expires);
                }

                late = validated;
            }
            else if (validated.Exception is not null and not SecurityTokenExpiredException && throttle.Count(RejectedTokens) is { } rejected)
            {
                var failure = validated.Exception.GetType().Name;
                LogTokenRejected(Logger, failure, rejected);
            }
        }

        if (string.IsNullOrEmpty(refreshToken) || !CanIssueCookies)
        {
            return AuthenticateResult.NoResult();
        }

        return await RefreshAsync(refreshToken, late);
    }

    /// <inheritdoc />
    protected override async Task HandleSignInAsync(ClaimsPrincipal user, AuthenticationProperties? properties)
    {
        ArgumentNullException.ThrowIfNull(user);
        properties ??= new AuthenticationProperties();
        if (!tokens.CanIssue)
        {
            if (!properties.Items.ContainsKey(ContinuationItem))
            {
                throw new InvalidOperationException("Nobody signs in at this process (Hosting:Role): the authentication server does it.");
            }

            // The change is made; the token that does not know of it goes, and the next request has a new one issued. The
            // sign-in is bound to no other security stamp here: a change that sets one binds it itself (AccountSaves), and
            // the renewal asks whether it stands.
            cookies.DropAccess(Context);
            return;
        }

        var claimTypes = identityOptions.Value.ClaimsIdentity;
        if (!Guid.TryParse(user.FindFirstValue(claimTypes.UserIdClaimType), out var userId)
            || user.FindFirstValue(claimTypes.SecurityStampClaimType) is not { } securityStamp)
        {
            throw new InvalidOperationException("The principal must come from the Identity claims factory (user id and security stamp).");
        }

        // A refresh of the current sign-in (new password, language, photo, signing out elsewhere) keeps the sign-in; anything
        // else starts a new sign-in and ends the one this browser had (see the remarks of the class).
        var current = await HandleAuthenticateOnceSafeAsync();
        var currentSignIn = current.Succeeded ? JwtTokenService.ReadSignIn(current.Principal.Identity as ClaimsIdentity) : null;
        var sameUser = current.Succeeded && current.Principal.FindFirstValue(AppClaimTypes.Subject) == userId.ToString();

        RefreshResult? family;
        var begins = !properties.Items.ContainsKey(ContinuationItem);
        if (properties.Items.ContainsKey(ContinuationItem))
        {
            // From the stamp the request was authenticated under when its own changes lead to the account's; otherwise only a
            // family bound to the account's stamp already goes on (a parallel change of this browser, review R1-A03).
            family = currentSignIn is not null && sameUser && _authenticatedStamp is { } stamp
                ? await refreshTokens.RebindAsync(currentSignIn.Id, userId, saves.OwnsStamp(userId, stamp, securityStamp) ? stamp : securityStamp, securityStamp, Context.RequestAborted)
                : null;
            if (family is null)
            {
                // The sign-in was ended since the request was authenticated (or a parallel request of this browser changed the
                // account once more and goes on itself): the cookies stay as they are, and the next renewal decides.
                LogNotContinued(Logger, userId);
                return;
            }
        }
        else
        {
            // Not the request's token: the factors were right and the pending sign-in is used up, so the sign-in begins and is
            // audited though its client is gone (review R1-C01).
            family = await refreshTokens.CreateAsync(
                userId,
                securityStamp,
                user.FindFirstValue(AppClaimTypes.AuthenticationMethod),
                properties.IsPersistent,
                Context.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString(),
                properties.GetParameter<DateTimeOffset?>(DeviceSinceParameter),
                CancellationToken.None) ?? throw new SignInRefusedException();
        }

        var now = TimeProvider.GetUtcNow();
        var notAfter = family.ExpiresAt;
        if (!begins && family.NeedsDeviceProof && current.Properties?.ExpiresUtc is { } presented && presented < notAfter)
        {
            notAfter = presented;
        }

        if (!begins && notAfter.ToUnixTimeSeconds() <= now.ToUnixTimeSeconds())
        {
            // The last second of the sign-in, or of the token a device's key renews: the change of the request is saved, so
            // it is answered as usual, and the next request is told whether the sign-in still stands (review R1-C03).
            return;
        }

        IssuedAccessToken issued;
        try
        {
            issued = tokens.IssueAccessToken(user.Claims, family.SignIn!, notAfter, now);
        }
        catch (SigningKeyUnavailableException) when (begins)
        {
            // No token for the sign-in that just began: it is taken back, and the one this browser had stands, so the
            // person tries again instead of being left with neither.
            await refreshTokens.RevokeAsync(family.SignIn!.Id);
            throw;
        }
        catch (SigningKeyUnavailableException)
        {
            // A continuation (review R1-D02): the change of the request is saved and the sign-in is bound to it, so the
            // request is answered as usual — a 503 here told the person that a new password or new recovery codes, shown
            // this once only, were not there. The access token that does not know of the change goes, as in a process
            // without the key, and the next request has one issued; a refresh token this request rotated still reaches
            // the browser.
            LogNotSigned(Logger, userId);
            cookies.DropAccess(Context);
            return;
        }

        if (begins && currentSignIn is not null)
        {
            await refreshTokens.RevokeAsync(currentSignIn.Id);
        }

        cookies.Set(Context, family, issued, begins);
    }

    /// <inheritdoc />
    protected override async Task HandleSignOutAsync(AuthenticationProperties? properties)
    {
        var current = await HandleAuthenticateOnceSafeAsync();
        if (current.Succeeded && JwtTokenService.ReadSignIn(current.Principal.Identity as ClaimsIdentity) is { } signIn)
        {
            await refreshTokens.RevokeAsync(signIn.Id);
        }
        else if (cookies.Read(Context, JwtDefaults.RefreshTokenCookie) is { Length: > 0 } refreshToken)
        {
            await refreshTokens.RevokeAsync(refreshToken);
        }

        cookies.Delete(Context);
    }

    /// <inheritdoc />
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        // Only the browser whose sign-in ended forgets what it kept: a stranger's 401 tells nothing of the kind.
        if (_signInEnded)
        {
            ClearSiteData.Write(Response);
        }

        // RFC 9068 §4, RFC 6750 §3: the challenge, with invalid_token only for a sign-in that was presented.
        BearerChallenge.Write(Response, _signInEnded);

        // The pages are the client application: every protected address is an API or a resource, so no redirects.
        return TypedResults.Problem(
            detail: Texts.T("Увійдіть, щоб продовжити."),
            statusCode: StatusCodes.Status401Unauthorized,
            extensions: new Dictionary<string, object?> { ["code"] = "unauthenticated" }).ExecuteAsync(Context);
    }

    /// <inheritdoc />
    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
        => TypedResults.Problem(
            detail: Texts.T("У Вас немає дозволу на цю дію. Якщо вона потрібна для роботи, зверніться до адміністратора."),
            statusCode: StatusCodes.Status403Forbidden,
            extensions: new Dictionary<string, object?> { ["code"] = "permission_required" }).ExecuteAsync(Context);

    /// <summary>
    /// Tells the request who its person is: the token names nobody (<see cref="SignInStanding"/>). The claims are the
    /// token issuer's like all others of the identity.
    /// </summary>
    /// <param name="identity">The identity of the access token.</param>
    /// <param name="fullName">The full name.</param>
    /// <param name="shortName">The name with initials.</param>
    /// <param name="email">The e-mail address.</param>
    private static void Name(ClaimsIdentity identity, string fullName, string shortName, string? email)
    {
        var issuer = identity.FindFirst(AppClaimTypes.Subject)?.Issuer ?? ClaimsIdentity.DefaultIssuer;
        identity.AddClaim(new Claim(AppClaimTypes.FullName, fullName, ClaimValueTypes.String, issuer, issuer));
        identity.AddClaim(new Claim(AppClaimTypes.ShortName, shortName, ClaimValueTypes.String, issuer, issuer));
        if (!string.IsNullOrEmpty(email))
        {
            identity.AddClaim(new Claim(AppClaimTypes.Email, email, ClaimValueTypes.String, issuer, issuer));
        }
    }

    /// <summary>
    /// Logs access tokens rejected for another reason than expiry (a forged or foreign token, a replaced key): the kind of the
    /// newest failure without its stack, once a minute (anybody can send such a token: audit RATE-06).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="failure">The type of the validation failure.</param>
    /// <param name="count">The tokens rejected since the last line.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "A JWT access token was rejected ({Failure}); {Count} since the last such line")]
    private static partial void LogTokenRejected(ILogger logger, string failure, int count);

    /// <summary>
    /// Logs a sign-in that was not continued after a change of the request.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The sign-in of account {UserId} changed since the request was authenticated: its tokens were not issued again")]
    private static partial void LogNotContinued(ILogger logger, Guid userId);

    /// <summary>
    /// Logs a change whose request got no new tokens because the signing key made no signature.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The signing key made no signature after a change of account {UserId} was saved: the request is answered as usual, its access token is taken back and the next request has one issued")]
    private static partial void LogNotSigned(ILogger logger, Guid userId);

    /// <summary>
    /// Logs requests with the refresh token of a bound sign-in and no access token, once a minute: its browser renews before
    /// it sends anything, so somebody else may hold a copy of the cookie.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="familyId">The newest sign-in.</param>
    /// <param name="count">Such requests since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The sign-in {FamilyId}, bound to its device, was presented without an access token or a proof and was not renewed; {Count} such requests since the last line")]
    private static partial void LogUnproven(ILogger logger, Guid familyId, int count);

    /// <summary>
    /// Lets a request in by its access token while the sign-in itself stands: a token lives for minutes after a sign-out
    /// elsewhere, a new password or a block. A changing request asks the database; a read may use an answer a few seconds old,
    /// so the requests of one page cost one query.
    /// </summary>
    /// <param name="validated">The validated token.</param>
    /// <param name="signIn">Its sign-in.</param>
    /// <param name="expires">Its expiry.</param>
    /// <returns>The authentication result.</returns>
    private async Task<AuthenticateResult> AcceptAsync(TokenValidationResult validated, SignInContext signIn, DateTimeOffset expires)
    {
        var changes = !HttpMethods.IsGet(Request.Method) && !HttpMethods.IsHead(Request.Method) && !HttpMethods.IsOptions(Request.Method);
        var standing = Guid.TryParse(validated.ClaimsIdentity.FindFirst(AppClaimTypes.Subject)?.Value, out var userId)
            ? await refreshTokens.FindStandingAsync(signIn.Id, userId, fresh: changes, Context.RequestAborted)
            : null;
        if (standing is null)
        {
            _signInEnded = true;
            return AuthenticateResult.NoResult();
        }

        if (changes)
        {
            _authenticatedStamp = standing.SecurityStamp;
            saves.Authenticated(userId, signIn.Id);
        }

        Name(validated.ClaimsIdentity, standing.FullName, standing.ShortName, standing.Email);
        return Success(validated.ClaimsIdentity, signIn, expires);
    }

    /// <summary>
    /// Rotates the refresh token and issues a new access token.
    /// </summary>
    /// <param name="refreshToken">The refresh token from the cookie.</param>
    /// <param name="late">The request's access token when it is over but still within the clock skew.</param>
    /// <returns>The authentication result.</returns>
    private async Task<AuthenticateResult> RefreshAsync(string refreshToken, TokenValidationResult? late)
    {
        RenewedSignIn renewed;
        try
        {
            renewed = await renewal.RenewAsync(Context, refreshToken, provenGeneration: null);
        }
        catch (SignInUnavailableException)
        {
            return await WithoutRenewalAsync(late);
        }

        if (renewed.Outcome.Status == RefreshStatus.Limited)
        {
            // The sign-in stands and the browser keeps its cookies.
            _pause = renewed.Outcome.RetryAfter;
            return AuthenticateResult.Fail("The sign-in renews its tokens too often.");
        }

        if (renewed.Outcome.Status == RefreshStatus.ProofRequired)
        {
            return WithoutProof(renewed.Outcome.SignIn!.Id);
        }

        if (renewed is not { Standing: { } standing, Access: { } issued })
        {
            _signInEnded = true;
            return AuthenticateResult.Fail("The sign-in is no longer valid.");
        }

        _authenticatedStamp = standing.SecurityStamp;
        Name(issued.Identity, standing.FullName, standing.ShortName, standing.Email);
        return Success(issued.Identity, renewed.Outcome.SignIn!, issued.ExpiresAt);
    }

    /// <summary>
    /// Decides about a request whose sign-in nobody could renew now. Nothing is known against the sign-in, so nobody is signed
    /// out: a token within the clock skew still lets its person in, an address open to everybody is served as to a stranger,
    /// and any other request is asked to come again.
    /// </summary>
    /// <param name="late">The request's access token when it is within the clock skew.</param>
    /// <returns>The authentication result.</returns>
    private async Task<AuthenticateResult> WithoutRenewalAsync(TokenValidationResult? late)
    {
        if (late is not null && JwtTokenService.ReadSignIn(late.ClaimsIdentity) is { } signIn)
        {
            return await AcceptAsync(late, signIn, new DateTimeOffset(late.SecurityToken.ValidTo, TimeSpan.Zero));
        }

        _unavailable = Context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is null;
        return AuthenticateResult.NoResult();
    }

    /// <summary>
    /// Lets nobody in by the refresh cookie of a sign-in only the key of its device renews. The sign-in goes on and the
    /// browser keeps its cookies: whoever sent this proved nothing, for it or against it.
    /// </summary>
    /// <param name="familyId">The sign-in.</param>
    /// <returns>The authentication result.</returns>
    private AuthenticateResult WithoutProof(Guid familyId)
    {
        if (Request.Headers.ContainsKey(DeviceHeaders.Skipped))
        {
            // The browser itself could not reach the renewal: a 401 would sign the person out over a passing failure. Only
            // the steps of a sign-in and signing out, open to anybody, go on without one.
            var safe = HttpMethods.IsGet(Request.Method) || HttpMethods.IsHead(Request.Method) || HttpMethods.IsOptions(Request.Method);
            _renewalSkipped = safe || Context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is null;
        }
        else if (throttle.Count(UnprovenSignIns) is { } count)
        {
            LogUnproven(Logger, familyId, count);
        }

        return AuthenticateResult.NoResult();
    }

    /// <summary>
    /// Builds a successful result.
    /// </summary>
    /// <param name="identity">The identity of the access token.</param>
    /// <param name="signIn">The sign-in.</param>
    /// <param name="expires">The expiry of the access token.</param>
    /// <returns>The result.</returns>
    private AuthenticateResult Success(ClaimsIdentity identity, SignInContext signIn, DateTimeOffset expires)
    {
        var properties = new AuthenticationProperties { IsPersistent = signIn.IsPersistent, IssuedUtc = signIn.AuthenticatedAt, ExpiresUtc = expires };
        properties.Items[ContinuationItem] = "1";
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), properties, Scheme.Name));
    }
}
