using System.Text.Encodings.Web;
using System.Text.Json;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// What the worker of the browser (<c>push-worker.js</c>) shows. It is encrypted for that browser alone, so it names the item
/// as an e-mail does; like an e-mail it quotes no message, comment or file name and names no person.
/// </summary>
/// <param name="Title">What happened.</param>
/// <param name="Body">The number or title of the item; empty when it would name a person.</param>
/// <param name="Url">The path of the item in the cabinet.</param>
/// <param name="Tag">A newer message with the same tag replaces the older one on the screen.</param>
/// <param name="Lang">The language of the texts.</param>
internal sealed record PushPayload(string Title, string Body, string Url, string Tag, string Lang)
{
    /// <summary>
    /// The longest <see cref="Body"/>.
    /// </summary>
    internal const int BodyMaxLength = 200;

    /// <summary>
    /// How the message is written: Ukrainian letters as they are, or it would be three times as long.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Writes the message of a notification.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="language">The language of the recipient.</param>
    /// <param name="today">The day in Kyiv.</param>
    /// <returns>The message.</returns>
    public static PushPayload Of(DeliverableNotification notification, string? language, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(notification);

        // The subject of a chat is often the name of the person who writes.
        var body = notification.Kind == NotificationKind.ChatMessage ? string.Empty : Shorten(notification.Subject);
        return EmailLayout.InLanguage(language, () => new PushPayload(
            NotificationTitles.Of(notification, today),
            body,
            NotificationLinks.PathOf(notification),
            notification.Id.ToString("N"),
            Languages.Current));
    }

    /// <summary>
    /// Writes the test message.
    /// </summary>
    /// <param name="language">The language of the recipient.</param>
    /// <returns>The message.</returns>
    public static PushPayload Test(string? language) => EmailLayout.InLanguage(language, static () => new PushPayload(
        Texts.T("Пробне сповіщення"),
        Texts.T("Сповіщення на цьому пристрої працюють."),
        NotificationEmailComposer.SettingsPath,
        "test",
        Languages.Current));

    /// <summary>
    /// Writes the message as JSON that fits one push message.
    /// </summary>
    /// <returns>The bytes.</returns>
    public byte[] ToBytes()
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        return bytes.Length <= PushEncryption.MaxPlaintext ? bytes : JsonSerializer.SerializeToUtf8Bytes(this with { Body = string.Empty, Url = "/" }, Json);
    }

    /// <summary>
    /// Writes a title on one line, not too long and never cut inside a character.
    /// </summary>
    /// <param name="text">The title.</param>
    /// <returns>The text.</returns>
    private static string Shorten(string text)
    {
        var line = string.Concat(text.Select(static c => char.IsControl(c) ? ' ' : c));
        if (line.Length <= BodyMaxLength)
        {
            return line;
        }

        var end = char.IsHighSurrogate(line[BodyMaxLength - 2]) ? BodyMaxLength - 2 : BodyMaxLength - 1;
        return string.Concat(line.AsSpan(0, end), "…");
    }
}
