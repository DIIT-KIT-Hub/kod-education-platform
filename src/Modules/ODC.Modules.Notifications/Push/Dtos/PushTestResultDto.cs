namespace ODC.Modules.Notifications.Push.Dtos;

/// <summary>
/// What became of a test notification.
/// </summary>
/// <param name="Sent">How many browsers' push services took it.</param>
/// <param name="Failed">How many did not.</param>
public sealed record PushTestResultDto(int Sent, int Failed);
