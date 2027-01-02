using System.ComponentModel.DataAnnotations;
using ODC.Modules.Notifications.Delivery.Domain;

namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// The new settings of the e-mails, all of them, and of the other channels, which stay as they are when left out.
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
/// <param name="Revision">The revision of the settings that were shown.</param>
/// <param name="Push">What the person's browsers tell of; left out, it does not change.</param>
/// <param name="Telegram">What Telegram tells of; left out, it does not change.</param>
public sealed record NotificationSettingsRequestDto(
    [Display(Name = "Листи про сповіщення"), Required] bool? EmailEnabled,
    [Display(Name = "Година зведення"), Required, Range(0, 23)] int? DigestHour,
    [Display(Name = "Документи, що чекають на Вас"), Required] DeliveryMode? DocumentsAction,
    [Display(Name = "Перебіг Ваших документів"), Required] DeliveryMode? DocumentsProgress,
    [Display(Name = "Чати"), Required] DeliveryMode? Chats,
    [Display(Name = "Відповіді в новинах"), Required] DeliveryMode? News,
    [Display(Name = "Звернення до підтримки"), Required] DeliveryMode? Requests,
    [Display(Name = "Файли та імпорт"), Required] DeliveryMode? Exchange,
    [Display(Name = "Угоди"), Required] DeliveryMode? Deals,
    [Display(Name = "Версія налаштувань"), Required] int? Revision,
    ChannelCategoriesRequestDto? Push = null,
    ChannelCategoriesRequestDto? Telegram = null)
{
    /// <summary>
    /// The preferences the settings stand for.
    /// </summary>
    /// <param name="current">The current ones: what the request leaves out stays.</param>
    /// <returns>The preferences.</returns>
    internal DeliveryPreferences ToPreferences(DeliveryPreferences current) => current with
    {
        EmailEnabled = EmailEnabled ?? DeliveryPreferences.Default.EmailEnabled,
        DigestHour = DigestHour ?? DeliveryPreferences.DefaultDigestHour,
        Email = new Dictionary<NotificationCategory, DeliveryMode>
        {
            [NotificationCategory.DocumentsAction] = DocumentsAction ?? DeliveryPreferences.DefaultModeOf(NotificationCategory.DocumentsAction),
            [NotificationCategory.DocumentsProgress] = DocumentsProgress ?? DeliveryPreferences.DefaultModeOf(NotificationCategory.DocumentsProgress),
            [NotificationCategory.Chats] = Chats ?? DeliveryPreferences.DefaultModeOf(NotificationCategory.Chats),
            [NotificationCategory.News] = News ?? DeliveryPreferences.DefaultModeOf(NotificationCategory.News),
            [NotificationCategory.Requests] = Requests ?? DeliveryPreferences.DefaultModeOf(NotificationCategory.Requests),
            [NotificationCategory.Exchange] = Exchange ?? DeliveryPreferences.DefaultModeOf(NotificationCategory.Exchange),
            [NotificationCategory.Deals] = Deals ?? DeliveryPreferences.DefaultModeOf(NotificationCategory.Deals),
        },
        Push = Push?.ToModes() ?? current.Push,
        Telegram = Telegram?.ToModes() ?? current.Telegram,
    };
}
