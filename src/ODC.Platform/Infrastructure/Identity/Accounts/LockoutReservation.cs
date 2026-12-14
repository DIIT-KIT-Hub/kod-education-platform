namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// An attempt reserved by <see cref="AccountLockout.ReserveAsync"/>: counted as a failure before its code or password is
/// checked.
/// </summary>
/// <param name="Allowed">Whether the attempt may go on (counted); <see langword="false"/> while the account is locked out.</param>
/// <param name="Failures">The failures counted with this attempt.</param>
/// <param name="LockedUntil">The end of the lockout, if the account is locked out (now or by this attempt).</param>
/// <param name="Locks">Whether this attempt reached the threshold and locked the account out.</param>
/// <param name="Current">Whether the account the request holds was the database's when the attempt was reserved (review
/// R1-Y01). When it was not, another request changed the account since the request read it: the request's account kept
/// its stale concurrency stamp, so its next save fails, and the request should read it again
/// (<see cref="AccountSaves.RefreshAsync"/>) before deciding anything on it.</param>
public sealed record LockoutReservation(bool Allowed, int Failures, DateTimeOffset? LockedUntil, bool Locks, bool Current);
