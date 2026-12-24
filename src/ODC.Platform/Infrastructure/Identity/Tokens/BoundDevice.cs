using ODC.Platform.Infrastructure.Identity.DeviceBinding;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The sign-in of an authentic refresh token and the key of its device.
/// </summary>
/// <param name="FamilyId">The sign-in.</param>
/// <param name="UserId">The user.</param>
/// <param name="Key">The key, or <see langword="null"/> when the sign-in is bound to none.</param>
public sealed record BoundDevice(Guid FamilyId, Guid UserId, DeviceKey? Key);
