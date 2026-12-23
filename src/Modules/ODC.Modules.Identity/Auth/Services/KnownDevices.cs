using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Options;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// The browsers that signed in successfully (OWASP device cookies, review L2): the <c>__Host-Http-odc.device</c> cookie,
/// encrypted with Data Protection, holds a random nonce per account that completed a sign-in there (at most
/// <see cref="MaxAccounts"/>, the newest kept) with the moment it was issued. A password typed on such a browser is
/// guarded per device (<see cref="ODC.Platform.Infrastructure.Identity.Guards.SignInGuardStore.DeviceKey"/>) and by
/// nothing else (review R1-Q03: not by the pause of its source either), so wrong passwords from elsewhere, which lock the
/// account for unknown devices, never lock its owner out of a known one.
/// </summary>
/// <remarks>
/// Every completed sign-in issues a new nonce for its account (the device's earlier failures are forgotten with it). The
/// cookie proves only that the browser once signed in: the password and the second factor are still asked for, so a
/// copied cookie gives a guesser the allowance of one device once
/// (<see cref="SignInThrottleOptions.KnownDeviceLockThreshold"/> wrong passwords over the nonce's whole life, after which
/// it counts as unknown until a sign-in completes on it again; review R1-Q02), never a way in. A nonce older than
/// <see cref="SignInThrottleOptions.KnownDeviceLifetime"/> is ignored.
/// </remarks>
/// <param name="httpContextAccessor">The current request.</param>
/// <param name="dataProtection">Encrypts the cookie.</param>
/// <param name="options">The limits.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class KnownDevices(
    IHttpContextAccessor httpContextAccessor,
    IDataProtectionProvider dataProtection,
    IOptions<SignInThrottleOptions> options,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The name of the cookie.
    /// </summary>
    public const string CookieName = "__Host-Http-odc.device";

    /// <summary>
    /// The most accounts one browser remembers (a shared computer).
    /// </summary>
    public const int MaxAccounts = 5;

    /// <summary>
    /// Encrypts the cookie.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector("ODC.Identity.KnownDevice.v1");

    /// <summary>
    /// Finds the nonce this browser holds for an account.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <returns>The nonce, or <see langword="null"/> when the browser is unknown to the account.</returns>
    public string? Find(Guid userId)
        => Read().FirstOrDefault(d => d.UserId == userId).Nonce;

    /// <summary>
    /// Remembers this browser for an account that completed a sign-in here: a new nonce for it.
    /// </summary>
    /// <param name="userId">The account.</param>
    public void Remember(Guid userId)
    {
        if (httpContextAccessor.HttpContext is not { Response.HasStarted: false } context)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        Device[] devices =
        [
            new(userId, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), now),
            .. Read().Where(d => d.UserId != userId).OrderByDescending(static d => d.IssuedAt).Take(MaxAccounts - 1),
        ];
        var value = string.Join(';', devices.Select(static d => string.Create(CultureInfo.InvariantCulture, $"{d.UserId:N}:{d.Nonce}:{d.IssuedAt.ToUnixTimeSeconds()}")));
        context.Response.Cookies.Append(CookieName, _protector.Protect(value), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
            MaxAge = options.Value.KnownDeviceLifetime,
        });
    }

    /// <summary>
    /// Reads the devices of the request's cookie that are still within their lifetime.
    /// </summary>
    /// <returns>The devices (none when the cookie is missing or cannot be read).</returns>
    private List<Device> Read()
    {
        if (httpContextAccessor.HttpContext?.Request.Cookies[CookieName] is not { Length: > 0 } cookie)
        {
            return [];
        }

        string value;
        try
        {
            value = _protector.Unprotect(cookie);
        }
        catch (CryptographicException)
        {
            return [];
        }

        var oldest = timeProvider.GetUtcNow() - options.Value.KnownDeviceLifetime;
        var devices = new List<Device>();
        foreach (var entry in value.Split(';', StringSplitOptions.RemoveEmptyEntries).Take(MaxAccounts))
        {
            var parts = entry.Split(':');
            if (parts.Length == 3
                && Guid.TryParseExact(parts[0], "N", out var userId)
                && parts[1].Length == 32
                && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
                && DateTimeOffset.FromUnixTimeSeconds(seconds) is var issuedAt
                && issuedAt > oldest)
            {
                devices.Add(new Device(userId, parts[1], issuedAt));
            }
        }

        return devices;
    }

    /// <summary>
    /// One account remembered by the browser.
    /// </summary>
    /// <param name="UserId">The account.</param>
    /// <param name="Nonce">The random nonce (hex).</param>
    /// <param name="IssuedAt">When it was issued.</param>
    private readonly record struct Device(Guid UserId, string? Nonce, DateTimeOffset IssuedAt);
}
