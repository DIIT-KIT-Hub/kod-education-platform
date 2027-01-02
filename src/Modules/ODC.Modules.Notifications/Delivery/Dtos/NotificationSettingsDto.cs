using ODC.Modules.Notifications.Delivery.Domain;

namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// How the person is told of notifications outside the cabinet.
/// </summary>
/// <param name="EmailEnabled">Whether e-mails about notifications are sent (the master switch).</param>
/// <param name="DigestHour">The hour of the digest, 0 to 23 in Kyiv.</param>
/// <param name="DocumentsAction">Documents that wait for the person.</param>
/// <param name="DocumentsProgress">What happens to the person's documents.</param>
/// <param name="Chats">New messages.</param>
/// <param name="News">Answers under the news.</param>
/// <param name="Requests">Requests to the support.</param>
/// <param name="Exchange">The person's exports and imports made in the background.</param>
/// <param name="Deals">What happens in the person's deal rooms.</param>
/// <param name="EmailConfirmed">Whether the owner proved the address: until then nothing is sent to it.</param>
/// <param name="EmailAvailable">Whether the server sends e-mails.</param>
/// <param name="Push">The notifications of the person's browsers.</param>
/// <param name="Telegram">The messages of the cabinet's bot in Telegram.</param>
/// <param name="Revision">The number of the last change, which a new choice names.</param>
public sealed record NotificationSettingsDto(
    bool EmailEnabled,
    int DigestHour,
    DeliveryMode DocumentsAction,
    DeliveryMode DocumentsProgress,
    DeliveryMode Chats,
    DeliveryMode News,
    DeliveryMode Requests,
    DeliveryMode Exchange,
    DeliveryMode Deals,
    bool EmailConfirmed,
    bool EmailAvailable,
    ChannelSettingsDto Push,
    ChannelSettingsDto Telegram,
    int Revision);
