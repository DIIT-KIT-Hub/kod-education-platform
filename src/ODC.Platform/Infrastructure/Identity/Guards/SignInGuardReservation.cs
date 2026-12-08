namespace ODC.Platform.Infrastructure.Identity.Guards;

/// <summary>
/// An attempt reserved by <see cref="SignInGuardStore.ReserveAsync"/>.
/// </summary>
/// <param name="Key">The key.</param>
/// <param name="Allowed">Whether the attempt may go on (counted); <see langword="false"/> while the key is locked.</param>
/// <param name="Failures">The failures counted with this attempt.</param>
/// <param name="LockedUntil">The end of the lock, if the key is locked (now or by this attempt).</param>
/// <param name="Locks">Whether this attempt reached the threshold and locked the key.</param>
public sealed record SignInGuardReservation(string Key, bool Allowed, int Failures, DateTimeOffset? LockedUntil, bool Locks);
