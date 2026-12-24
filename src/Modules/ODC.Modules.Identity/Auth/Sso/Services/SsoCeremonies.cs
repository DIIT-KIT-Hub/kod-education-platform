using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Keeps a sign-in at a provider between the two requests of the cabinet in the cookie <c>__Host-Http-odc.sso</c>, encrypted
/// with Data Protection: the state, the nonce, the PKCE verifier, the provider and when it began. It binds the answer to the
/// browser that asked (no forged or injected answer signs anybody in) and is used up by the first answer that carries its
/// state (<see cref="TwoFactorRedemptions"/>, for every server).
/// </summary>
/// <remarks>
/// The one cookie of the cabinet that is <c>SameSite=Lax</c>: the provider's page leads the browser back, and a
/// <c>Strict</c> cookie does not come with a navigation another site began. It opens nothing by itself.
/// </remarks>
/// <param name="httpContextAccessor">The current request.</param>
/// <param name="dataProtection">Encrypts the cookie.</param>
/// <param name="redemptions">The ceremonies that were answered.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SsoCeremonies(
    IHttpContextAccessor httpContextAccessor,
    IDataProtectionProvider dataProtection,
    TwoFactorRedemptions redemptions,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The name of the cookie.
    /// </summary>
    public const string CookieName = "__Host-Http-odc.sso";

    /// <summary>
    /// How long the person may take at the provider.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Encrypts the cookie.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector("ODC.Identity.SsoCeremony.v1");

    /// <summary>
    /// Makes the PKCE challenge of a verifier (RFC 7636, S256).
    /// </summary>
    /// <param name="verifier">The verifier.</param>
    /// <returns>The challenge.</returns>
    public static string ChallengeOf(string verifier) => Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    /// <summary>
    /// Begins a sign-in, in place of one this browser had begun.
    /// </summary>
    /// <param name="providerId">The provider.</param>
    /// <param name="returnUrl">The page the person wanted.</param>
    /// <param name="rememberMe">Whether they asked to stay signed in.</param>
    /// <returns>The ceremony.</returns>
    public SsoCeremony Begin(Guid providerId, string? returnUrl, bool rememberMe)
    {
        var ceremony = new SsoCeremony(
            Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)),
            providerId,
            RandomText(),
            RandomText(),
            RandomText(),
            timeProvider.GetUtcNow().ToUnixTimeSeconds(),
            returnUrl,
            rememberMe);
        Context().Response.Cookies.Append(CookieName, _protector.Protect(JsonSerializer.Serialize(ceremony)), Cookie(Lifetime));
        return ceremony;
    }

    /// <summary>
    /// Takes the sign-in this browser began, when the answer carries its state: the cookie goes, and the ceremony is used up
    /// whatever the answer proves. An answer with another state leaves it: whoever sends a browser such an answer ends nothing.
    /// </summary>
    /// <param name="state">The state of the answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ceremony, or <see langword="null"/> when none in force has that state.</returns>
    public async Task<SsoCeremony?> TakeAsync(string? state, CancellationToken cancellationToken)
    {
        var context = Context();
        if (string.IsNullOrEmpty(state) || Read(context.Request.Cookies[CookieName]) is not { } ceremony)
        {
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(ceremony.State)))
        {
            return null;
        }

        context.Response.Cookies.Delete(CookieName, Cookie(null));
        var expires = DateTimeOffset.FromUnixTimeSeconds(ceremony.IssuedAt) + Lifetime;
        return expires > timeProvider.GetUtcNow() && await redemptions.RedeemAsync("sso:" + ceremony.Id, expires, cancellationToken) ? ceremony : null;
    }

    /// <summary>
    /// A random text of 256 bits (43 characters: what PKCE asks of a verifier).
    /// </summary>
    /// <returns>The text.</returns>
    private static string RandomText() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// The cookie's attributes.
    /// </summary>
    /// <param name="maxAge">How long the browser keeps it.</param>
    /// <returns>The attributes.</returns>
    private static CookieOptions Cookie(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        IsEssential = true,
        MaxAge = maxAge,
    };

    /// <summary>
    /// Decrypts a cookie.
    /// </summary>
    /// <param name="cookie">The value.</param>
    /// <returns>The ceremony, or <see langword="null"/> when it is none of the cabinet's.</returns>
    private SsoCeremony? Read(string? cookie)
    {
        if (string.IsNullOrEmpty(cookie))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SsoCeremony>(_protector.Unprotect(cookie));
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The current request.
    /// </summary>
    /// <returns>The request.</returns>
    private HttpContext Context() => httpContextAccessor.HttpContext ?? throw new InvalidOperationException("A provider is asked only in a request.");
}
