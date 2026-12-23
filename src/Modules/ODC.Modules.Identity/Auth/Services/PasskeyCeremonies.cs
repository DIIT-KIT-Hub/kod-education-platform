using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// Keeps the challenge of a passkey between the two requests of a ceremony (the options, then the browser's answer) in
/// the cookie <c>__Host-Http-odc.passkey</c>, encrypted with Data Protection: what it was issued for, for which account, until
/// when, and Identity's state with the random challenge. A challenge answers once (<see cref="TwoFactorRedemptions"/>, for
/// every server), so a recorded answer opens nothing again, and one issued for a sign-in never adds a passkey.
/// </summary>
/// <param name="httpContextAccessor">The current request.</param>
/// <param name="dataProtection">Encrypts the cookie.</param>
/// <param name="redemptions">The challenges that were answered.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class PasskeyCeremonies(
    IHttpContextAccessor httpContextAccessor,
    IDataProtectionProvider dataProtection,
    TwoFactorRedemptions redemptions,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The name of the cookie.
    /// </summary>
    public const string CookieName = "__Host-Http-odc.passkey";

    /// <summary>
    /// The error code of every refused passkey, at the sign-in and at the confirmation of a sensitive action.
    /// </summary>
    public const string FailedCode = "passkey_failed";

    /// <summary>
    /// The longest answer of a browser, for a sign-in, a confirmation and a new passkey.
    /// </summary>
    public const int CredentialMaxLength = 32 * 1024;

    /// <summary>
    /// How long a challenge is answered: a little longer than the browser waits for the person.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Encrypts the cookie.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector("ODC.Identity.PasskeyCeremony.v1");

    /// <summary>
    /// Keeps the state of a ceremony that begins, in place of one this browser had begun.
    /// </summary>
    /// <param name="ceremony">What the passkey is asked for.</param>
    /// <param name="userId">The account (<see cref="Guid.Empty"/> for a sign-in: the passkey names it).</param>
    /// <param name="state">Identity's state.</param>
    public void Begin(PasskeyCeremony ceremony, Guid userId, string state)
    {
        var expires = timeProvider.GetUtcNow() + Lifetime;
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var value = string.Create(CultureInfo.InvariantCulture, $"{id}|{(int)ceremony}|{userId:N}|{expires.ToUnixTimeSeconds()}|{state}");
        Context().Response.Cookies.Append(CookieName, _protector.Protect(value), Cookie(Lifetime));
    }

    /// <summary>
    /// Takes the state of the ceremony this browser began: the cookie goes, and the challenge is used up whatever the
    /// answer proves.
    /// </summary>
    /// <param name="ceremony">What the answer is for.</param>
    /// <param name="userId">The account (<see cref="Guid.Empty"/> for a sign-in).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Identity's state, or <see langword="null"/> when there is none in force.</returns>
    public async Task<string?> TakeAsync(PasskeyCeremony ceremony, Guid userId, CancellationToken cancellationToken)
    {
        var context = Context();
        if (context.Request.Cookies[CookieName] is not { Length: > 0 } cookie)
        {
            return null;
        }

        context.Response.Cookies.Delete(CookieName, Cookie(null));
        string[] parts;
        try
        {
            parts = _protector.Unprotect(cookie).Split('|', 5);
        }
        catch (CryptographicException)
        {
            return null;
        }

        if (parts.Length != 5
            || parts[1] != ((int)ceremony).ToString(CultureInfo.InvariantCulture)
            || parts[2] != userId.ToString("N")
            || !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return null;
        }

        var expires = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return expires > timeProvider.GetUtcNow() && await redemptions.RedeemAsync("passkey:" + parts[0], expires, cancellationToken) ? parts[4] : null;
    }

    /// <summary>
    /// The cookie's attributes.
    /// </summary>
    /// <param name="maxAge">How long the browser keeps it.</param>
    /// <returns>The attributes.</returns>
    private static CookieOptions Cookie(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        MaxAge = maxAge,
    };

    /// <summary>
    /// The current request.
    /// </summary>
    /// <returns>The request.</returns>
    private HttpContext Context() => httpContextAccessor.HttpContext ?? throw new InvalidOperationException("A passkey is asked for only in a request.");
}
