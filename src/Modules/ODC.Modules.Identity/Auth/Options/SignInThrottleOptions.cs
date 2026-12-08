using System.ComponentModel.DataAnnotations;
using ODC.Platform.Infrastructure.Identity.Guards;

namespace ODC.Modules.Identity.Auth.Options;

/// <summary>
/// The limits of password guessing (section <c>Authentication:SignIn</c>), in three layers checked before a password is
/// hashed (review R1-T01): a source (an unknown device by its address, a known device by its cookie) waits after a few
/// wrong passwords; a typed address locks every unknown device after many from everywhere; a known device that guesses
/// too often counts as unknown (OWASP "device cookies", review L2: the owner's own devices are never locked out by
/// guessing from elsewhere).
/// </summary>
public sealed class SignInThrottleOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Authentication:SignIn";

    /// <summary>
    /// Gets or sets the wrong passwords of one source answered without a wait.
    /// </summary>
    [Range(1, 1000)]
    public int FreeFailures { get; set; } = 5;

    /// <summary>
    /// Gets or sets the first wait of a source after its free failures (twice as long after each further one).
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan FirstDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the longest wait of a source.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets how long a source's failures are remembered after its last wait.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "7.00:00:00")]
    public TimeSpan SourceWindow { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets the most sources one server remembers (a source costs about 100 bytes): past it, the ones whose
    /// memory ends first are forgotten. The address and device locks live in the database and stay.
    /// </summary>
    [Range(1000, 10_000_000)]
    public int MaxSources { get; set; } = 100_000;

    /// <summary>
    /// Gets or sets the wrong passwords of one address from unknown devices within <see cref="AccountWindow"/>, from
    /// everywhere, that lock it for unknown devices.
    /// </summary>
    [Range(2, 10_000)]
    public int AccountLockThreshold { get; set; } = 30;

    /// <summary>
    /// Gets or sets the window of an address's failures; a failure at the threshold starts it again, so a guesser gets one
    /// try per lock, never a fresh allowance.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "7.00:00:00")]
    public TimeSpan AccountWindow { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Gets or sets how long an address refuses unknown devices once locked.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "7.00:00:00")]
    public TimeSpan AccountLockout { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets the wrong passwords of one known device within <see cref="AccountWindow"/> after which it counts as
    /// unknown for <see cref="KnownDeviceLockout"/> (a stolen device cookie buys only these tries).
    /// </summary>
    [Range(1, 1000)]
    public int KnownDeviceLockThreshold { get; set; } = 10;

    /// <summary>
    /// Gets or sets how long a known device that guessed too often counts as unknown.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "7.00:00:00")]
    public TimeSpan KnownDeviceLockout { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Gets or sets how long a browser stays a known device of an account after its last complete sign-in (password and
    /// second factor); every sign-in renews it.
    /// </summary>
    [Range(typeof(TimeSpan), "1.00:00:00", "730.00:00:00")]
    public TimeSpan KnownDeviceLifetime { get; set; } = TimeSpan.FromDays(180);

    /// <summary>
    /// Gets the limits of an address.
    /// </summary>
    internal SignInGuardLimits AddressLimits => new(AccountLockThreshold, AccountWindow, AccountLockout);

    /// <summary>
    /// Gets the limits of a known device.
    /// </summary>
    internal SignInGuardLimits DeviceLimits => new(KnownDeviceLockThreshold, AccountWindow, KnownDeviceLockout);
}
