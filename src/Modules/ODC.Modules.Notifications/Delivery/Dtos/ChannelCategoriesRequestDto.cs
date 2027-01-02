using System.ComponentModel.DataAnnotations;
using ODC.Modules.Notifications.Delivery.Domain;

namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// What a channel other than e-mail is to tell the person of, all the categories.
/// </summary>
/// <param name="DocumentsAction">Documents that wait for the person.</param>
/// <param name="DocumentsProgress">What happens to the person's documents.</param>
/// <param name="Chats">New messages.</param>
/// <param name="News">Answers under the news.</param>
/// <param name="Requests">Requests to the support.</param>
/// <param name="Exchange">The person's exports and imports made in the background.</param>
/// <param name="Deals">What happens in the person's deal rooms.</param>
public sealed record ChannelCategoriesRequestDto(
    [Display(Name = "Документи, що чекають на Вас"), Required] bool? DocumentsAction,
    [Display(Name = "Перебіг Ваших документів"), Required] bool? DocumentsProgress,
    [Display(Name = "Чати"), Required] bool? Chats,
    [Display(Name = "Відповіді в новинах"), Required] bool? News,
    [Display(Name = "Звернення до підтримки"), Required] bool? Requests,
    [Display(Name = "Файли та імпорт"), Required] bool? Exchange,
    [Display(Name = "Угоди"), Required] bool? Deals)
{
    /// <summary>
    /// The modes the choice stands for.
    /// </summary>
    /// <returns>The modes of every category.</returns>
    internal IReadOnlyDictionary<NotificationCategory, DeliveryMode> ToModes() => new Dictionary<NotificationCategory, DeliveryMode>
    {
        [NotificationCategory.DocumentsAction] = ModeOf(DocumentsAction),
        [NotificationCategory.DocumentsProgress] = ModeOf(DocumentsProgress),
        [NotificationCategory.Chats] = ModeOf(Chats),
        [NotificationCategory.News] = ModeOf(News),
        [NotificationCategory.Requests] = ModeOf(Requests),
        [NotificationCategory.Exchange] = ModeOf(Exchange),
        [NotificationCategory.Deals] = ModeOf(Deals),
    };

    /// <summary>
    /// The mode of a choice.
    /// </summary>
    /// <param name="chosen">Whether the category is told of.</param>
    /// <returns>The mode.</returns>
    private static DeliveryMode ModeOf(bool? chosen) => chosen == true ? DeliveryMode.Immediately : DeliveryMode.Off;
}
