namespace ODC.Platform.Infrastructure.Identity.Guards;

/// <summary>
/// An attempt counted twice (review SF-4): by the network it came from and, with a higher ceiling, by the account.
/// </summary>
/// <param name="Source">The reservation of the network.</param>
/// <param name="Account">The reservation of the account, or <see langword="null"/> when the network was refused already.</param>
public sealed record SignInGuardPair(SignInGuardReservation Source, SignInGuardReservation? Account)
{
    /// <summary>
    /// Gets a value indicating whether the attempt may be made.
    /// </summary>
    public bool Allowed => Account is { Allowed: true };

    /// <summary>
    /// Gets a value indicating whether this attempt locked the network or the account.
    /// </summary>
    public bool Locks => Allowed && Deciding.Locks;

    /// <summary>
    /// Gets the reservation that refused or locked: the account's when it did, else the network's.
    /// </summary>
    public SignInGuardReservation Deciding => Account is { Allowed: false } or { Locks: true } ? Account : Source;
}
