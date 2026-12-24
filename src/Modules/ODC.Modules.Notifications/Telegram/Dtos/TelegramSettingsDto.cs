namespace ODC.Modules.Notifications.Telegram.Dtos;

/// <summary>
/// The person's link with the cabinet's bot in Telegram. The chat itself is never shown.
/// </summary>
/// <param name="Available">Whether the server has a bot.</param>
/// <param name="BotName">The user name of the bot, or <see langword="null"/> without one.</param>
/// <param name="LinkedAt">When the person linked their chat, or <see langword="null"/> when none is linked.</param>
public sealed record TelegramSettingsDto(bool Available, string? BotName, DateTimeOffset? LinkedAt);
