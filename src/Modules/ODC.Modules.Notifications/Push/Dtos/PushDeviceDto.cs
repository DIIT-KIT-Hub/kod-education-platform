namespace ODC.Modules.Notifications.Push.Dtos;

/// <summary>
/// A browser the person turned the notifications on in. Its address and keys are never shown.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Browser">The browser and its system ("Chrome, Windows"); empty when unknown.</param>
/// <param name="CreatedAt">When the notifications were turned on.</param>
/// <param name="LastSuccessAt">When the last message got through, if any did.</param>
/// <param name="Fingerprint">The SHA-256 of the subscription's address (base64url): a browser recognizes itself by it.</param>
public sealed record PushDeviceDto(Guid Id, string Browser, DateTimeOffset CreatedAt, DateTimeOffset? LastSuccessAt, string Fingerprint);
