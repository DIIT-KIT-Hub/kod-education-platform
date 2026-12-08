namespace ODC.Platform.Infrastructure.Identity.Guards;

/// <summary>
/// The limits of a <see cref="SignInGuard"/>.
/// </summary>
/// <param name="Threshold">The wrong passwords within the window that lock the key.</param>
/// <param name="Window">How long failures count (started again by every failure at the threshold).</param>
/// <param name="Lockout">How long a lock lasts.</param>
public sealed record SignInGuardLimits(int Threshold, TimeSpan Window, TimeSpan Lockout);
