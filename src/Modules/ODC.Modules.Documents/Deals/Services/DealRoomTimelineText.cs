using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Dtos;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The words of the timeline of a deal room in its file.
/// </summary>
internal static class DealRoomTimelineText
{
    /// <summary>
    /// What a line says.
    /// </summary>
    /// <param name="item">The line.</param>
    /// <returns>The text in the language of the interface.</returns>
    public static string Of(DealRoomTimelineItemDto item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Kind is { } kind ? OfRoom(kind) : OfDocument(item.DocumentEvent);
    }

    /// <summary>
    /// What happened to the room.
    /// </summary>
    /// <param name="kind">The event.</param>
    /// <returns>The text.</returns>
    private static string OfRoom(DealRoomEventKind kind) => kind switch
    {
        DealRoomEventKind.Created => Texts.T("Угоду створено"),
        DealRoomEventKind.MemberAdded => Texts.T("Учасника додано до угоди"),
        DealRoomEventKind.MemberRemoved => Texts.T("Учасника вилучено з угоди"),
        DealRoomEventKind.MemberLeft => Texts.T("Учасник вийшов з угоди"),
        DealRoomEventKind.DocumentAdded => Texts.T("Документ додано до угоди"),
        DealRoomEventKind.DocumentRemoved => Texts.T("Документ вилучено з угоди"),
        DealRoomEventKind.OfferMade => Texts.T("Запропоновано файл"),
        DealRoomEventKind.OfferAccepted => Texts.T("Запропонований файл прийнято"),
        DealRoomEventKind.OfferDeclined => Texts.T("Запропонований файл відхилено"),
        DealRoomEventKind.OfferExpired => Texts.T("Запропонований файл видалено: його не розглянули вчасно"),
        DealRoomEventKind.Closed => Texts.T("Угоду закрито"),
        DealRoomEventKind.Reopened => Texts.T("Угоду відкрито знову"),
        DealRoomEventKind.Archived => Texts.T("Угоду перенесено до архіву"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>
    /// What happened to a document (one of those <c>HistoryTimeline.IsForRoom</c> lets through).
    /// </summary>
    /// <param name="type">The event.</param>
    /// <returns>The text.</returns>
    private static string OfDocument(DocumentHistoryEventType? type) => type switch
    {
        DocumentHistoryEventType.Sent => Texts.T("Документ надіслано за маршрутом"),
        DocumentHistoryEventType.Signed => Texts.T("Документ підписано"),
        DocumentHistoryEventType.Sealed => Texts.T("На документ накладено печатку"),
        DocumentHistoryEventType.Approved => Texts.T("Документ погоджено"),
        DocumentHistoryEventType.Acknowledged => Texts.T("Документ узято до відома"),
        DocumentHistoryEventType.Refused => Texts.T("Документ відхилено"),
        DocumentHistoryEventType.Completed => Texts.T("Маршрут документа завершено"),
        DocumentHistoryEventType.AnnulmentStarted => Texts.T("Запропоновано анулювати документ"),
        DocumentHistoryEventType.AnnulmentDeclined => Texts.T("Анулювання документа відхилено"),
        DocumentHistoryEventType.Annulled => Texts.T("Документ анульовано"),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };
}
