using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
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
/// </remarks>
/// <param name="options">The scheme options.</param>
/// <param name="logger">The logger factory.</param>
/// <param name="encoder">The URL encoder.</param>
/// <param name="tokens">The access token service.</param>
/// <param name="cookies">The encryption of the token cookies.</param>
/// <param name="refreshTokens">The refresh token store.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="claimsFactory">Builds the user's claims.</param>
/// <param name="identityOptions">The Identity options (claim types).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="saves">The security stamps this request's own changes set; told which sign-in the request has.</param>
/// <param name="throttle">Keeps rejected tokens from filling the log.</param>
/// <param name="outbox">The e-mail queue (the owner is told of a copied refresh token).</param>
/// <param name="emailOptions">The e-mail settings.</param>
public sealed partial class JwtAuthenticationHandler(
    IOptionsMonitor<JwtAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    JwtTokenService tokens,
    TokenCookies cookies,
    RefreshTokenStore refreshTokens,
    UserManager<User> userManager,
    IUserClaimsPrincipalFactory<User> claimsFactory,
    IOptions<IdentityOptions> identityOptions,
    IAuditLogger audit,
    AccountSaves saves,
    LogThrottle throttle,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions) : SignInAuthenticationHandler<JwtAuthenticationOptions>(options, logger, encoder), IAuthenticationRequestHandler
{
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
    /// The security stamp the request was authenticated under, when the database was asked (a changing request, a renewed
    /// sign-in); a read authenticated by its access token alone continues nothing.
    /// </summary>
    private string? _authenticatedStamp;

    /// <summary>
    /// The cookies the response will carry, or <see langword="null"/> while it keeps those of the browser; the last
    /// decision of the request wins.
    /// </summary>
    private PendingCookies? _cookies;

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
    /// Gets a value indicating whether the response can still carry new cookies (not after the response started, and not
    /// on a WebSocket upgrade, whose 101 response browsers may not take cookies from). A refresh token is rotated only
    /// when the answer can carry its successor; an answer the network loses is what the reuse interval is for
    /// (<see cref="JwtOptions.RefreshTokenReuseInterval"/>).
    /// </summary>
    private bool CanIssueCookies => !Response.HasStarted && !Context.WebSockets.IsWebSocketRequest;

    /// <summary>
    /// Answers a request whose sign-in renews its tokens too often, before the pipeline goes on: served as a stranger's it
    /// would tell the client that the person is signed out. The authentication middleware asks this first; the result of
    /// the authentication is kept for the rest of the request.
    /// </summary>
    /// <returns>Whether the request was answered.</returns>
    public async Task<bool> HandleRequestAsync()
    {
        await HandleAuthenticateOnceAsync();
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
        // The client's page, its files and the health words answer everybody alike: no token is read or renewed for them, nor
        // for an address nothing answers at (GET /x.png: review PIPE-03). The routing runs before the authentication.
        if (Context.GetEndpoint() is not { } endpoint || endpoint.Metadata.GetMetadata<WithoutSignInAttribute>() is not null)
        {
            return AuthenticateResult.NoResult();
        }

        var accessToken = ReadCookie(JwtDefaults.AccessTokenCookie);
        var refreshToken = ReadCookie(JwtDefaults.RefreshTokenCookie);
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

                // The sign-in itself must stand: an access token lives for minutes after a sign-out elsewhere, a new
                // password or a block. A changing request asks the database; a read may use an answer a few seconds old,
                // so the requests of one page cost one query.
                if (!renew)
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

        return await RefreshAsync(refreshToken);
    }

    /// <inheritdoc />
    protected override async Task HandleSignInAsync(ClaimsPrincipal user, AuthenticationProperties? properties)
    {
        ArgumentNullException.ThrowIfNull(user);
        properties ??= new AuthenticationProperties();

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
            family = await refreshTokens.CreateAsync(
                userId,
                securityStamp,
                user.FindFirstValue(AppClaimTypes.AuthenticationMethod),
                properties.IsPersistent,
                Context.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString(),
                Context.RequestAborted) ?? throw new SignInRefusedException();
            if (currentSignIn is not null)
            {
                await refreshTokens.RevokeAsync(currentSignIn.Id);
            }
        }

        SetCookies(family, tokens.IssueAccessToken(user.Claims, family.SignIn!, family.ExpiresAt, TimeProvider.GetUtcNow()));
    }

    /// <inheritdoc />
    protected override async Task HandleSignOutAsync(AuthenticationProperties? properties)
    {
        var current = await HandleAuthenticateOnceSafeAsync();
        if (current.Succeeded && JwtTokenService.ReadSignIn(current.Principal.Identity as ClaimsIdentity) is { } signIn)
        {
            await refreshTokens.RevokeAsync(signIn.Id);
        }
        else if (ReadCookie(JwtDefaults.RefreshTokenCookie) is { Length: > 0 } refreshToken)
        {
            await refreshTokens.RevokeAsync(refreshToken);
        }

        DeleteCookies();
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
    /// Builds the attributes of the token cookies.
    /// </summary>
    /// <param name="expires">The expiry, or <see langword="null"/> for a browser session cookie.</param>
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
    /// Logs that the cookies of a response were written without knowing whether the sign-in still stands.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Whether the sign-in still stands could not be checked before its cookies were written")]
    private static partial void LogStandingUnknown(ILogger logger, Exception exception);

    /// <summary>
    /// Reads the token of a cookie of the request.
    /// </summary>
    /// <param name="name">The name of the cookie.</param>
    /// <returns>The token, or <see langword="null"/> without a readable cookie.</returns>
    private string? ReadCookie(string name) => cookies.Unprotect(name, Request.Cookies[name]);

    /// <summary>
    /// Rotates the refresh token and issues a new access token.
    /// </summary>
    /// <param name="refreshToken">The refresh token from the cookie.</param>
    /// <returns>The authentication result.</returns>
    private async Task<AuthenticateResult> RefreshAsync(string refreshToken)
    {
        var refreshed = await refreshTokens.RefreshAsync(refreshToken, Context.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString(), Context.RequestAborted);
        if (refreshed.Status == RefreshStatus.Limited)
        {
            // The sign-in stands and the browser keeps its cookies.
            _pause = refreshed.RetryAfter;
            return AuthenticateResult.Fail("The sign-in renews its tokens too often.");
        }

        if (refreshed.Status == RefreshStatus.Reused)
        {
            await ReportAsync(refreshed, AuditActions.SessionRevoked, "Повторно використано старий refresh-токен: вхід завершено");
        }
        else if (refreshed.FromElsewhere)
        {
            await ReportAsync(refreshed, AuditActions.SessionAnomaly, "Щойно замінений refresh-токен надійшов з іншого браузера або мережі; вхід не завершено");
        }

        if (refreshed.Status != RefreshStatus.Refreshed)
        {
            _signInEnded = true;
            DeleteCookies();
            return AuthenticateResult.Fail("The refresh token is not valid.");
        }

        // The user is read afresh: a blocked account or a new security stamp ends the sign-in here.
        var user = await userManager.FindByIdAsync(refreshed.UserId!.Value.ToString());
        var stamp = refreshed.SecurityStamp;
        if (user is { IsActive: true } && user.SecurityStamp != stamp)
        {
            // A change of the same browser (a new password) may have bound the family to its new stamp while the token was
            // rotated (review R1-A03): then the sign-in stands. The family of one an administrator ended is bound to the old
            // stamp still.
            stamp = await refreshTokens.FindCurrentStampAsync(refreshed.SignIn!.Id, user.Id, Context.RequestAborted);
        }

        if (user is null || !user.IsActive || stamp is null)
        {
            await refreshTokens.RevokeAsync(refreshed.SignIn!.Id);
            _signInEnded = true;
            DeleteCookies();
            return AuthenticateResult.Fail("The sign-in is no longer valid.");
        }

        _authenticatedStamp = stamp;
        saves.Authenticated(user.Id, refreshed.SignIn!.Id);
        var principal = await claimsFactory.CreateAsync(user);
        var issued = tokens.IssueAccessToken(principal.Claims, refreshed.SignIn, refreshed.ExpiresAt, TimeProvider.GetUtcNow());
        SetCookies(refreshed, issued);
        Name(issued.Identity, user.FullName, user.ShortName, user.Email);
        return Success(issued.Identity, refreshed.SignIn, issued.ExpiresAt);
    }

    /// <summary>
    /// Audits a rotated refresh token that came back and, when it looks copied (<see cref="RefreshResult.FromElsewhere"/>),
    /// tells the owner by e-mail, in one save. It runs to its end even when whoever presented the token hangs up.
    /// </summary>
    /// <param name="refreshed">The result of the refresh.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="details">The audit details.</param>
    /// <returns>A task that completes when both are saved.</returns>
    private async Task ReportAsync(RefreshResult refreshed, string action, string details)
    {
        var user = await userManager.FindByIdAsync(refreshed.UserId!.Value.ToString());
        if (refreshed.FromElsewhere && user is { IsActive: true, Email: not null })
        {
            outbox.Enqueue(AccountEmails.SignInCopied(user, refreshed.Status == RefreshStatus.Reused, emailOptions.Value.SiteUrl));
        }

        await audit.WriteAsync(action, refreshed.UserId, user?.FullName, details, CancellationToken.None);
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

    /// <summary>
    /// Gives the response the token cookies. A persistent sign-in keeps them until the access token expires and the
    /// sign-in's absolute lifetime ends; otherwise they are browser session cookies, so closing the browser signs out.
    /// </summary>
    /// <param name="family">The refresh token family (its current token, when it changed, and its end).</param>
    /// <param name="access">The access token.</param>
    private void SetCookies(RefreshResult family, IssuedAccessToken access)
    {
        // A continuation changes no refresh token: one this very request rotated before still has to reach the browser.
        var rotated = family.Token is null && _cookies?.Family is { } earlier && earlier.SignIn!.Id == family.SignIn!.Id ? earlier.Token : family.Token;
        Decide(new PendingCookies(family with { Token = rotated }, access));
    }

    /// <summary>
    /// Removes both token cookies.
    /// </summary>
    private void DeleteCookies()
    {
        if (Response.HasStarted)
        {
            return;
        }

        Decide(new PendingCookies(null, null));
    }

    /// <summary>
    /// Remembers what the cookies of the response will be; the first decision registers their writing.
    /// </summary>
    /// <param name="decision">The decision.</param>
    private void Decide(PendingCookies decision)
    {
        if (_cookies is null)
        {
            Response.OnStarting(WriteCookiesAsync);
        }

        _cookies = decision;
    }

    /// <summary>
    /// Writes the decided cookies as the response starts. Tokens of a sign-in that ended while the request ran (its own
    /// change ended it, or somebody else's) are not written: the browser keeps cookies that are good for nothing.
    /// </summary>
    /// <returns>A task that completes when they are written.</returns>
    private async Task WriteCookiesAsync()
    {
        Response.Headers.CacheControl = "no-store";
        if (_cookies is not { Family: { } family, Access: { } access })
        {
            Response.Cookies.Delete(JwtDefaults.AccessTokenCookie, CookieOptions(null));
            Response.Cookies.Delete(JwtDefaults.RefreshTokenCookie, CookieOptions(null));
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
            LogStandingUnknown(Logger, exception);
        }

        var persistent = family.SignIn!.IsPersistent;
        Response.Cookies.Append(JwtDefaults.AccessTokenCookie, cookies.Protect(JwtDefaults.AccessTokenCookie, access.Token), CookieOptions(persistent ? access.ExpiresAt : null));
        if (family.Token is { } refreshToken)
        {
            Response.Cookies.Append(JwtDefaults.RefreshTokenCookie, cookies.Protect(JwtDefaults.RefreshTokenCookie, refreshToken), CookieOptions(persistent ? family.EndsAt : null));
        }
    }

    /// <summary>
    /// What the cookies of the response will be.
    /// </summary>
    /// <param name="Family">The sign-in whose tokens they carry, or <see langword="null"/> to remove them.</param>
    /// <param name="Access">Its access token.</param>
    private sealed record PendingCookies(RefreshResult? Family, IssuedAccessToken? Access);
}
