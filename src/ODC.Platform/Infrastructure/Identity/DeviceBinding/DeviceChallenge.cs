namespace ODC.Platform.Infrastructure.Identity.DeviceBinding;

/// <summary>
/// What a challenge of this cabinet still in force was issued for.
/// </summary>
/// <param name="Kind">What it may be answered for.</param>
/// <param name="FamilyId">The sign-in.</param>
/// <param name="Generation">The generation of its refresh token when the challenge was issued.</param>
public sealed record DeviceChallenge(DeviceChallengeKind Kind, Guid FamilyId, int Generation);
