namespace ODC.Platform.Infrastructure.Identity.Guards;

/// <summary>
/// The wrong passwords of one typed address (from every unknown device) or of one known device within a window, and the
/// lock they led to (review R1-T01, L2). Shared by every server: <see cref="SignInGuardStore"/> reserves an attempt and
/// checks the lock in one atomic statement, before the password is hashed.
/// </summary>
/// <remarks>
/// The key is a SHA-256 of the address as Identity normalizes it (<see cref="SignInGuardStore.AddressKey"/>) or of a
/// known device's nonce (<see cref="SignInGuardStore.DeviceKey"/>): neither the address nor the nonce is stored, and a
/// row exists for an address with an account exactly as for one without, so the rows reveal nothing. Rows whose window
/// and lock are over are deleted by <see cref="SignInGuardCleanupService"/>.
/// </remarks>
public sealed class SignInGuard
{
    /// <summary>
    /// The length of <see cref="Key"/> (hex SHA-256).
    /// </summary>
    public const int KeyLength = 64;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInGuard"/> class.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="failures">The wrong passwords in the window.</param>
    /// <param name="windowEndsAt">The end of the window.</param>
    /// <param name="lockedUntil">The end of the lock, if any.</param>
    public SignInGuard(string key, int failures, DateTimeOffset windowEndsAt, DateTimeOffset? lockedUntil)
    {
        Key = key;
        Failures = failures;
        WindowEndsAt = windowEndsAt;
        LockedUntil = lockedUntil;
    }

    /// <summary>
    /// Gets the hex SHA-256 of the address or of the device.
    /// </summary>
    public string Key { get; private set; }

    /// <summary>
    /// Gets the wrong passwords counted in the window (an attempt is counted before its password is checked and taken
    /// back when the password was right).
    /// </summary>
    public int Failures { get; private set; }

    /// <summary>
    /// Gets the end of the window; each failure that reaches the threshold starts it again.
    /// </summary>
    public DateTimeOffset WindowEndsAt { get; private set; }

    /// <summary>
    /// Gets the end of the lock: an address refuses every unknown device until then, a device counts as unknown.
    /// </summary>
    public DateTimeOffset? LockedUntil { get; private set; }
}
