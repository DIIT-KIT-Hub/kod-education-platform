namespace ODC.Modules.Notifications.Push.Dtos;

/// <summary>
/// The notifications of the person's browsers.
/// </summary>
/// <param name="PublicKey">The key a browser subscribes with (base64url), or <see langword="null"/> when the server sends no
/// such notifications.</param>
/// <param name="Devices">The browsers they are turned on in, the oldest first.</param>
public sealed record PushSettingsDto(string? PublicKey, IReadOnlyList<PushDeviceDto> Devices);
