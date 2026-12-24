namespace ODC.Modules.Notifications.Telegram.Dtos;

/// <summary>
/// The link that opens the bot and links the chat, shown once.
/// </summary>
/// <param name="Url">The address of the bot with the one-time code.</param>
/// <param name="ExpiresAt">When the code stops working.</param>
public sealed record TelegramInvitationDto(string Url, DateTimeOffset ExpiresAt);
