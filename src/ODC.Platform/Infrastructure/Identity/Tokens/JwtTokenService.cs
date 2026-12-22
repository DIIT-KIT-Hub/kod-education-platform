using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ODC.Platform.Infrastructure.Identity.SignIn;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Issues and validates the cabinet's JWTs: compact JWS (RFC 7515/7519) signed with ES256 and explicitly typed, so the
/// two kinds can never stand in for each other (RFC 8725 §3.11–3.12):
/// <list type="bullet">
/// <item><c>at+jwt</c> — the access token (RFC 9068 claims: <c>iss</c>, <c>aud</c>, <c>sub</c>, <c>iat</c>, <c>exp</c>,
/// <c>jti</c>, <c>client_id</c>) with the sign-in (<c>sid</c>, <c>auth_time</c>, <c>amr</c>), the language, the photo's
/// identifier and the effective permissions — never a name or an address, which anyone who reads the cookie would see (NIST
/// SP 800-63B-4 §5.1.1).</item>
/// <item><c>2fa+jwt</c> — the sign-in between the password and the second factor.</item>
/// </list>
/// Validation fixes the algorithm, type, issuer, audience, key (<c>kid</c>) and lifetime on the server (RFC 8725 §3.1–3.10).
/// Refresh tokens are not JWTs: they are opaque, rotated and checked against the server (<see cref="RefreshTokenStore"/>).
/// </summary>
public sealed class JwtTokenService
{
    /// <summary>
    /// The largest accepted token (the default of the handler is 250 KB; ours are about 2 KB).
    /// </summary>
    private const int MaximumTokenSize = 16 * 1024;

    /// <summary>
    /// The only client of the cabinet's API (<c>client_id</c>, RFC 9068 §2.2).
    /// </summary>
    private const string ClientId = "odc-web";

    /// <summary>
    /// What an access token takes from the principal of the claims factory: everything else — the names, the address, the
    /// security stamp — stays on the server.
    /// </summary>
    private static readonly HashSet<string> AccessClaimTypes =
    [
        AppClaimTypes.Subject,
        AppClaimTypes.Language,
        AppClaimTypes.Photo,
        AppClaimTypes.Permission,
    ];

    /// <summary>
    /// Claims never copied into a second-factor token: registered claims are set here, sign-in facts come from <see cref="SignInContext"/>.
    /// </summary>
    private static readonly HashSet<string> ReservedClaimTypes =
    [
        JwtRegisteredClaimNames.Iss,
        JwtRegisteredClaimNames.Aud,
        JwtRegisteredClaimNames.Exp,
        JwtRegisteredClaimNames.Nbf,
        JwtRegisteredClaimNames.Iat,
        JwtRegisteredClaimNames.Jti,
        JwtRegisteredClaimNames.Typ,
        AppClaimTypes.SessionId,
        AppClaimTypes.AuthenticationMethod,
        AppClaimTypes.AuthenticationTime,
        AppClaimTypes.Persistent,
    ];

    /// <summary>
    /// The token handler (thread-safe; caches the signature providers of the key).
    /// </summary>
    private readonly JsonWebTokenHandler _handler = new()
    {
        SetDefaultTimesOnTokenCreation = false,
        MaximumTokenSizeInBytes = MaximumTokenSize,
    };

    /// <summary>
    /// The signing key.
    /// </summary>
    private readonly JwtSigningKey _key;

    /// <summary>
    /// The token options.
    /// </summary>
    private readonly JwtOptions _options;

    /// <summary>
    /// The claim type of the security stamp, which must not leave the server.
    /// </summary>
    private readonly string _securityStampClaimType;

    /// <summary>
    /// The validation rules of access tokens.
    /// </summary>
    private readonly TokenValidationParameters _accessRules;

    /// <summary>
    /// The validation rules of second-factor tokens.
    /// </summary>
    private readonly TokenValidationParameters _twoFactorRules;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtTokenService"/> class.
    /// </summary>
    /// <param name="key">The signing key.</param>
    /// <param name="options">The token options.</param>
    /// <param name="identityOptions">The Identity options (claim types).</param>
    /// <param name="timeProvider">The clock lifetimes are checked against: the one tokens are issued with.</param>
    public JwtTokenService(JwtSigningKey key, IOptions<JwtOptions> options, IOptions<IdentityOptions> identityOptions, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(identityOptions);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _key = key;
        _options = options.Value;
        _securityStampClaimType = identityOptions.Value.ClaimsIdentity.SecurityStampClaimType;
        _accessRules = Rules(JwtDefaults.AccessTokenType, _options.Audience, JwtDefaults.AuthenticationScheme, AppClaimTypes.Name, timeProvider);
        _twoFactorRules = Rules(JwtDefaults.TwoFactorTokenType, TwoFactorAudience, IdentityConstants.TwoFactorUserIdScheme, ClaimTypes.Name, timeProvider);
    }

    /// <summary>
    /// Gets the audience of second-factor tokens.
    /// </summary>
    private string TwoFactorAudience => _options.Audience + ":2fa";

    /// <summary>
    /// Reads the sign-in facts from an access token identity.
    /// </summary>
    /// <param name="identity">The identity of an access token.</param>
    /// <returns>The sign-in, or <see langword="null"/> when the identity has no sign-in.</returns>
    public static SignInContext? ReadSignIn(ClaimsIdentity? identity)
    {
        if (identity is null
            || !Guid.TryParse(identity.FindFirst(AppClaimTypes.SessionId)?.Value, out var id)
            || !long.TryParse(identity.FindFirst(AppClaimTypes.AuthenticationTime)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return null;
        }

        return new SignInContext(
            id,
            DateTimeOffset.FromUnixTimeSeconds(seconds),
            identity.FindFirst(AppClaimTypes.AuthenticationMethod)?.Value,
            identity.HasClaim(AppClaimTypes.Persistent, "true"));
    }

    /// <summary>
    /// Reads which <c>2fa+jwt</c> token a pending sign-in came from (its <c>jti</c> and expiry), to use it once
    /// (<see cref="TwoFactorRedemptions"/>).
    /// </summary>
    /// <param name="identity">The identity of a validated second-factor token.</param>
    /// <returns>The token, or <see langword="null"/> when the identity names none.</returns>
    public static PendingSignInToken? ReadPendingToken(ClaimsIdentity? identity)
    {
        if (identity?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value is not { Length: > 0 and <= TwoFactorRedemption.TokenIdMaxLength } id
            || !long.TryParse(identity.FindFirst(JwtRegisteredClaimNames.Exp)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var expires))
        {
            return null;
        }

        return new PendingSignInToken(id, DateTimeOffset.FromUnixTimeSeconds(expires));
    }

    /// <summary>
    /// The fingerprint of a security stamp that a pending second-factor sign-in carries instead of the stamp itself.
    /// </summary>
    /// <param name="securityStamp">The account's security stamp.</param>
    /// <returns>The fingerprint.</returns>
    public static string StampFingerprint(string? securityStamp)
        => Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("odc-pending:" + (securityStamp ?? string.Empty))));

    /// <summary>
    /// Issues an access token for the claims of a user.
    /// </summary>
    /// <param name="userClaims">The user's claims from the Identity claims factory.</param>
    /// <param name="signIn">The sign-in the token belongs to.</param>
    /// <param name="notAfter">The end of the sign-in (the expiry of its refresh token): the token never outlives it.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The token and the identity it carries.</returns>
    public IssuedAccessToken IssueAccessToken(IEnumerable<Claim> userClaims, SignInContext signIn, DateTimeOffset notAfter, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(userClaims);
        ArgumentNullException.ThrowIfNull(signIn);

        // JWT times have a resolution of one second.
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        var expires = issuedAt + _options.AccessTokenLifetime;
        if (notAfter < expires)
        {
            expires = DateTimeOffset.FromUnixTimeSeconds(notAfter.ToUnixTimeSeconds());
        }

        if (expires <= issuedAt)
        {
            throw new InvalidOperationException("The sign-in has ended.");
        }

        List<Claim> claims =
        [
            .. userClaims.Where(static c => AccessClaimTypes.Contains(c.Type)).Select(static c => new Claim(c.Type, c.Value)),
            new(AppClaimTypes.SessionId, signIn.Id.ToString()),
            new(AppClaimTypes.AuthenticationTime, signIn.AuthenticatedAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64),
        ];
        if (signIn.AuthenticationMethod is { } method)
        {
            claims.Add(new Claim(AppClaimTypes.AuthenticationMethod, method));
        }

        if (signIn.IsPersistent)
        {
            claims.Add(new Claim(AppClaimTypes.Persistent, "true"));
        }

        if (claims.Find(static c => c.Type == AppClaimTypes.Subject) is null)
        {
            throw new InvalidOperationException("The principal has no user identifier.");
        }

        // The identity of this request must equal the one a validation of the token yields, including the claim issuer:
        // antiforgery tokens are bound to (sub, issuer), so a form rendered now must still validate after the next request.
        return new IssuedAccessToken(
            Create(JwtDefaults.AccessTokenType, _options.Audience, claims, issuedAt, expires),
            expires,
            new ClaimsIdentity(
                claims.Select(c => new Claim(c.Type, c.Value, c.ValueType, _options.Issuer, _options.Issuer)),
                JwtDefaults.AuthenticationScheme,
                AppClaimTypes.Name,
                AppClaimTypes.Role));
    }

    /// <summary>
    /// Issues the token of a sign-in that passed the password and waits for the second factor.
    /// </summary>
    /// <param name="claims">The claims Identity keeps between the steps (the user id, the login provider).</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The token and its expiry.</returns>
    public (string Token, DateTimeOffset ExpiresAt) IssueTwoFactor(IEnumerable<Claim> claims, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(claims);

        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        var expires = issuedAt + _options.TwoFactorTokenLifetime;
        var carried = claims.Where(c => !ReservedClaimTypes.Contains(c.Type) && c.Type != _securityStampClaimType).Select(static c => new Claim(c.Type, c.Value));
        return (Create(JwtDefaults.TwoFactorTokenType, TwoFactorAudience, carried, issuedAt, expires), expires);
    }

    /// <summary>
    /// Validates an access token. Never throws for a bad token: the result carries the reason.
    /// </summary>
    /// <param name="token">The compact token.</param>
    /// <returns>The validation result.</returns>
    public Task<TokenValidationResult> ValidateAccessTokenAsync(string token) => _handler.ValidateTokenAsync(token, _accessRules);

    /// <summary>
    /// Validates a second-factor token.
    /// </summary>
    /// <param name="token">The compact token.</param>
    /// <returns>The validation result.</returns>
    public Task<TokenValidationResult> ValidateTwoFactorTokenAsync(string token) => _handler.ValidateTokenAsync(token, _twoFactorRules);

    /// <summary>
    /// The lifetime check on the clock tokens are issued with (the handler's own check reads the system clock). It throws
    /// the handler's usual exceptions, so an expired token is still told apart from a forged one.
    /// </summary>
    /// <param name="timeProvider">The clock.</param>
    /// <returns>The validator.</returns>
    private static LifetimeValidator LifetimeOn(TimeProvider timeProvider)
        => (notBefore, expires, _, parameters) =>
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            if (expires is null)
            {
                throw new SecurityTokenNoExpirationException("The token has no expiry.");
            }

            if (notBefore is { } start && start > now + parameters.ClockSkew)
            {
                throw new SecurityTokenNotYetValidException("The token is not valid yet.") { NotBefore = start };
            }

            if (expires.Value < now - parameters.ClockSkew)
            {
                throw new SecurityTokenExpiredException("The token has expired.") { Expires = expires.Value };
            }

            return true;
        };

    /// <summary>
    /// Builds the validation rules of one token kind.
    /// </summary>
    /// <param name="type">The required <c>typ</c>.</param>
    /// <param name="audience">The required audience.</param>
    /// <param name="authenticationType">The authentication type of the resulting identity.</param>
    /// <param name="nameClaimType">The name claim type of the resulting identity.</param>
    /// <param name="timeProvider">The clock of the lifetime checks.</param>
    /// <returns>The rules.</returns>
    private TokenValidationParameters Rules(string type, string audience, string authenticationType, string nameClaimType, TimeProvider timeProvider) => new()
    {
        LifetimeValidator = LifetimeOn(timeProvider),
        ValidIssuer = _options.Issuer,
        ValidAudience = audience,
        IssuerSigningKeys = _key.VerificationKeys,
        ValidAlgorithms = [JwtSigningKey.Algorithm],
        ValidTypes = [type],
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        RequireSignedTokens = true,
        RequireExpirationTime = true,
        TryAllIssuerSigningKeys = false,
        ClockSkew = _options.ClockSkew,
        NameClaimType = nameClaimType,
        RoleClaimType = AppClaimTypes.Role,
        AuthenticationType = authenticationType,
    };

    /// <summary>
    /// Creates and signs a token.
    /// </summary>
    /// <param name="type">The <c>typ</c> header.</param>
    /// <param name="audience">The audience.</param>
    /// <param name="claims">The claims.</param>
    /// <param name="issuedAt">The issue moment.</param>
    /// <param name="expires">The expiry.</param>
    /// <returns>The compact token.</returns>
    private string Create(string type, string audience, IEnumerable<Claim> claims, DateTimeOffset issuedAt, DateTimeOffset expires)
    {
        var registered = new Dictionary<string, object> { [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N") };
        if (type == JwtDefaults.AccessTokenType)
        {
            registered["client_id"] = ClientId;
        }

        return _handler.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = type,
            Issuer = _options.Issuer,
            Audience = audience,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity(claims),
            Claims = registered,
            SigningCredentials = _key.SigningCredentials,
        });
    }
}
