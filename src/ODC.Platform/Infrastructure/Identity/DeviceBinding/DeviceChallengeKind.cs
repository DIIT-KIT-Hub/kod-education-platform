namespace ODC.Platform.Infrastructure.Identity.DeviceBinding;

/// <summary>
/// What a challenge may be answered for: one of a registration never serves for a renewal, nor the other way round.
/// </summary>
public enum DeviceChallengeKind
{
    /// <summary>The binding of a sign-in to a new key.</summary>
    Registration,

    /// <summary>The renewal of a bound sign-in.</summary>
    Refresh,
}
