using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// Encrypts the contents of the token cookies (RFC 10017 §6.1.3.2; NIST SP 800-63B-4 §5.1.1: the session secret of a
/// browser is opaque): whoever reads a cookie learns neither the account nor its permissions. Every cookie has a Data
/// Protection purpose of its own, so the value of one is worth nothing in another; the keys are in the master database, so
/// every server reads what another wrote. The encryption stops no replay of a stolen cookie: that is what the short access
/// token, the rotation and the check of the sign-in are for.
/// </summary>
/// <remarks>
/// A browser keeps a cookie of at most 4096 bytes. An access token with all 22 permissions is some 1.5 KB (a signature of
/// RSA instead of ECDSA adds a quarter of a kilobyte); the encryption adds some 100 bytes and base64url a third, which
/// makes some 2.2 KB (2.5 KB) with the attributes. <c>TokenCookiesTests</c> measures the largest one.
/// </remarks>
/// <param name="dataProtection">The encryption.</param>
/// <param name="throttle">Keeps unreadable cookies from filling the log.</param>
/// <param name="logger">The logger.</param>
public sealed partial class TokenCookies(IDataProtectionProvider dataProtection, LogThrottle throttle, ILogger<TokenCookies> logger)
{
    /// <summary>
    /// The kind of the log lines of unreadable cookies.
    /// </summary>
    private const string UnreadableCookies = "token-cookie-unreadable";

    /// <summary>
    /// Encrypts the access token.
    /// </summary>
    private readonly IDataProtector _access = dataProtection.CreateProtector("ODC.Authentication.Cookie.Access.v1");

    /// <summary>
    /// Encrypts the refresh token.
    /// </summary>
    private readonly IDataProtector _refresh = dataProtection.CreateProtector("ODC.Authentication.Cookie.Refresh.v1");

    /// <summary>
    /// Encrypts the token of a sign-in waiting for the second factor.
    /// </summary>
    private readonly IDataProtector _twoFactor = dataProtection.CreateProtector("ODC.Authentication.Cookie.TwoFactor.v1");

    /// <summary>
    /// Encrypts a token for its cookie.
    /// </summary>
    /// <param name="cookie">The name of the cookie (<see cref="JwtDefaults"/>).</param>
    /// <param name="token">The token.</param>
    /// <returns>The value of the cookie.</returns>
    public string Protect(string cookie, string token) => ProtectorOf(cookie).Protect(token);

    /// <summary>
    /// Reads the token of a cookie. A value this cabinet did not write for that cookie counts as no cookie.
    /// </summary>
    /// <param name="cookie">The name of the cookie (<see cref="JwtDefaults"/>).</param>
    /// <param name="value">The value the browser sent.</param>
    /// <returns>The token, or <see langword="null"/> without a readable one.</returns>
    public string? Unprotect(string cookie, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return ProtectorOf(cookie).Unprotect(value);
        }
        catch (CryptographicException)
        {
            if (throttle.Count(UnreadableCookies) is { } count)
            {
                LogUnreadable(logger, cookie, count);
            }

            return null;
        }
    }

    /// <summary>
    /// Logs token cookies that could not be decrypted, once a minute (anybody can send one: audit RATE-06).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="cookie">The name of the newest one.</param>
    /// <param name="count">The unreadable cookies since the last line.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "The token cookie {Cookie} could not be decrypted and was ignored; {Count} since the last such line")]
    private static partial void LogUnreadable(ILogger logger, string cookie, int count);

    /// <summary>
    /// Finds the encryption of a cookie.
    /// </summary>
    /// <param name="cookie">The name of the cookie.</param>
    /// <returns>Its protector.</returns>
    private IDataProtector ProtectorOf(string cookie) => cookie switch
    {
        JwtDefaults.AccessTokenCookie => _access,
        JwtDefaults.RefreshTokenCookie => _refresh,
        JwtDefaults.TwoFactorCookie => _twoFactor,
        _ => throw new ArgumentOutOfRangeException(nameof(cookie), cookie, "The cookie carries no token."),
    };
}
