using System.Globalization;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// The words of the e-mails, in the language of the recipient (<c>EmailLayout.InLanguage</c>): the titles say what the client's
/// notifications say (<c>features/notifications/lib/display.ts</c>).
/// </summary>
internal static class NotificationTitles
{
    /// <summary>
    /// What happened, with the day a reminder of a contract is about: that e-mail is of use only with its date (review R9-F01).
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="today">The day in Kyiv.</param>
    /// <returns>The title.</returns>
    public static string Of(DeliverableNotification notification, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (notification.Code is not { Length: >= 10 } code || !DateOnly.TryParseExact(code.AsSpan(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return Of(notification.Kind, notification.Count);
        }

        var shown = day.ToString("d MMMM yyyy", CultureInfo.CurrentCulture);
        return notification.Kind switch
        {
            NotificationKind.ContractExpiring => Texts.T("Договір діє до {0}", shown),
            NotificationKind.ContractNoticeDeadline when day < today => Texts.T("Строк повідомити про непродовження договору минув {0}", shown),
            NotificationKind.ContractNoticeDeadline => Texts.T("Договір продовжиться автоматично, якщо не повідомити про непродовження до {0}", shown),
            _ => Of(notification.Kind, notification.Count),
        };
    }

    /// <summary>
    /// What happened.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="count">How many events the notification stands for.</param>
    /// <returns>The title; a general one for a kind that has none yet.</returns>
    public static string Of(NotificationKind kind, int count) => kind switch
    {
        NotificationKind.NewsReply => Texts.T("Відповідь на Ваш коментар"),
        NotificationKind.DocumentToSign => Texts.T("Документ очікує Вашого підпису"),
        NotificationKind.DocumentSigned => Texts.T("Документ підписали всі підписанти"),
        NotificationKind.DocumentRejected => Texts.T("Документ відхилено"),
        NotificationKind.ChatMessage when count > 1 => Texts.T("Нові повідомлення: {0}", count),
        NotificationKind.ChatMessage => Texts.T("Нове повідомлення"),
        NotificationKind.TicketCreated => Texts.T("Нове звернення до підтримки"),
        NotificationKind.TicketReply => Texts.T("Нова відповідь у зверненні до підтримки"),
        NotificationKind.TicketAssigned => Texts.T("Вам призначено звернення до підтримки"),
        NotificationKind.TicketStatusChanged => Texts.T("Статус звернення до підтримки змінено"),
        NotificationKind.DocumentToApprove => Texts.T("Документ очікує Вашого погодження"),
        NotificationKind.DocumentToAcknowledge => Texts.T("Ознайомтеся з документом"),
        NotificationKind.DocumentForInformation => Texts.T("Документ надіслано Вам до відома"),
        NotificationKind.DocumentApproved => Texts.T("Документ погоджено"),
        NotificationKind.DocumentComment when count > 1 => Texts.T("Нові коментарі до документа: {0}", count),
        NotificationKind.DocumentComment => Texts.T("Новий коментар до документа"),
        NotificationKind.DocumentDeadlineSoon => Texts.T("Наближається строк документа, який чекає на Вас"),
        NotificationKind.DocumentOverdue => Texts.T("Строк минув: документ чекає на Вас"),
        NotificationKind.DocumentOverdueForAuthor => Texts.T("Учасники прострочили Ваш документ"),
        NotificationKind.DocumentDeadlineMoved => Texts.T("Строк документа змінено"),
        NotificationKind.DocumentTaskDone => Texts.T("Завдання за документом уже виконано"),
        NotificationKind.DocumentStepUnfilled => Texts.T("Етап документа нікому виконати"),
        NotificationKind.DocumentToAcquaint => Texts.T("Вас просять ознайомитися з документом"),
        NotificationKind.AcquaintanceOverdue => Texts.T("Строк минув: Ви ще не ознайомилися з документом"),
        NotificationKind.ResolutionAssigned => Texts.T("Вам дали доручення"),
        NotificationKind.ResolutionReported => Texts.T("За Вашим дорученням є звіт"),
        NotificationKind.ResolutionReturned => Texts.T("Ваш звіт за дорученням повернуто"),
        NotificationKind.ResolutionDone => Texts.T("Доручення виконано"),
        NotificationKind.ResolutionDueSoon => Texts.T("Наближається строк Вашого доручення"),
        NotificationKind.ResolutionOverdue => Texts.T("Ваше доручення прострочено"),
        NotificationKind.ResolutionOverdueForAuthor => Texts.T("Виконавці прострочили Ваше доручення"),
        NotificationKind.ResolutionDueMoved => Texts.T("Строк доручення змінено"),
        NotificationKind.DocumentToSeal => Texts.T("Документ очікує на печатку організації"),
        NotificationKind.ContractExpiring => Texts.T("Договір скоро спливає"),
        NotificationKind.ContractNoticeDeadline => Texts.T("Договір продовжиться автоматично, якщо не повідомити про непродовження"),
        NotificationKind.ContractExpired => Texts.T("Строк дії договору минув"),
        NotificationKind.AbsenceRecorded => Texts.T("Вам записали відсутність і призначили заступника"),
        NotificationKind.SubstituteAppointed => Texts.T("Вас призначено заступником"),
        NotificationKind.DocumentAnnulled => Texts.T("Документ анульовано"),
        NotificationKind.AppealAssigned => Texts.T("Вам передали звернення громадянина"),
        NotificationKind.AppealDueSoon => Texts.T("Наближається строк відповіді на звернення громадянина"),
        NotificationKind.AppealOverdue => Texts.T("Строк відповіді на звернення громадянина минув"),
        NotificationKind.AppealToReturn => Texts.T("Поверніть звернення заявнику"),
        NotificationKind.AppealFirstReview => Texts.T("Перевірте, чи не треба переслати звернення"),
        NotificationKind.AppealExtensionNotice => Texts.T("Дайте відповідь або письмово повідомте про продовження"),
        NotificationKind.ExportReady => Texts.T("Файл експорту готовий"),
        NotificationKind.ExportFailed => Texts.T("Не вдалося підготувати файл експорту"),
        NotificationKind.ImportReady => Texts.T("Файл перевірено: перегляньте звіт імпорту"),
        NotificationKind.ImportFinished => Texts.T("Імпорт завершено"),
        NotificationKind.ImportFailed => Texts.T("Імпорт не вдався"),
        NotificationKind.DealJoined => Texts.T("Вас додано до угоди"),
        NotificationKind.DealDocumentAdded when count > 1 => Texts.T("Нові документи в угоді: {0}", count),
        NotificationKind.DealDocumentAdded => Texts.T("Новий документ в угоді"),
        NotificationKind.DealOfferMade when count > 1 => Texts.T("Запропоновані файли чекають на рішення в угоді: {0}", count),
        NotificationKind.DealOfferMade => Texts.T("Запропонований файл чекає на рішення в угоді"),
        NotificationKind.DealOfferAccepted => Texts.T("Запропонований Вами файл прийнято"),
        NotificationKind.DealOfferDeclined => Texts.T("Запропонований Вами файл відхилено"),
        _ when NotificationCategories.Of(kind) == NotificationCategory.DocumentsAction => Texts.T("Документ чекає на Вас"),
        _ => Texts.T("Нове в документі"),
    };

    /// <summary>
    /// The name of a category, as the settings call it.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The name.</returns>
    public static string Of(NotificationCategory category) => category switch
    {
        NotificationCategory.DocumentsAction => Texts.T("Документи, що чекають на Вас"),
        NotificationCategory.Chats => Texts.T("Чати"),
        NotificationCategory.News => Texts.T("Відповіді в новинах"),
        NotificationCategory.Requests => Texts.T("Звернення до підтримки"),
        NotificationCategory.Exchange => Texts.T("Файли та імпорт"),
        NotificationCategory.Deals => Texts.T("Угоди"),
        _ => Texts.T("Перебіг Ваших документів"),
    };
}
