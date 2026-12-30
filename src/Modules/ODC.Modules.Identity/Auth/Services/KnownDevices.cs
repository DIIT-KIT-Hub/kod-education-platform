using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Options;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// The browsers that signed in successfully (OWASP device cookies, review L2): the <c>__Host-Http-odc.device</c> cookie,
/// encrypted with Data Protection, holds a random nonce per account that completed a sign-in there (at most
/// <see cref="MaxAccounts"/>, the newest kept) with the moment it was issued and that of the account's first sign-in there,
/// which the sign-ins that follow keep (<see cref="SinceOf"/>). A password typed on such a browser is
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
    /// The moment of this request, in the whole seconds the cookie keeps, once it was told as the first of a browser.
    /// </summary>
    private DateTimeOffset? _firstSeen;

    /// <summary>
    /// Finds the nonce this browser holds for an account.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <returns>The nonce, or <see langword="null"/> when the browser is unknown to the account.</returns>
    public string? Find(Guid userId)
        => Read().FirstOrDefault(d => d.UserId == userId).Nonce;

    /// <summary>
    /// Tells when an account first signed in on this browser: a sign-in on a new device ends no other of an earlier one
    /// (<see cref="ODC.Platform.Infrastructure.Identity.Tokens.FreshSignIns"/>).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <returns>The moment; for a browser unknown to the account that of this request, the same however often it is asked, so
    /// that the sign-in and the cookie tell one moment.</returns>
    public DateTimeOffset SinceOf(Guid userId)
    {
        var known = Read().Where(d => d.UserId == userId).Select(static d => (DateTimeOffset?)d.Since).FirstOrDefault();
        return known ?? (_firstSeen ??= DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().ToUnixTimeSeconds()));
    }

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
            new(userId, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), now, SinceOf(userId)),
            .. Read().Where(d => d.UserId != userId).OrderByDescending(static d => d.IssuedAt).Take(MaxAccounts - 1),
        ];
        var value = string.Join(';', devices.Select(static d => string.Create(CultureInfo.InvariantCulture, $"{d.UserId:N}:{d.Nonce}:{d.IssuedAt.ToUnixTimeSeconds()}:{d.Since.ToUnixTimeSeconds()}")));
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
    /// Reads a moment of the cookie.
    /// </summary>
    /// <param name="text">The seconds since the Unix epoch.</param>
    /// <returns>The moment, or <see langword="null"/> when the text is none.</returns>
    private static DateTimeOffset? ReadMoment(string text)
        => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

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
            if (parts.Length is 3 or 4
                && Guid.TryParseExact(parts[0], "N", out var userId)
                && parts[1].Length == 32
                && ReadMoment(parts[2]) is { } issuedAt
                && ReadMoment(parts[^1]) is { } since
                && issuedAt > oldest)
            {
                // A cookie of an earlier version has no fourth part: its device is known since that sign-in.
                devices.Add(new Device(userId, parts[1], issuedAt, since));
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
    /// <param name="Since">When the account first signed in here.</param>
    private readonly record struct Device(Guid UserId, string? Nonce, DateTimeOffset IssuedAt, DateTimeOffset Since);
}
