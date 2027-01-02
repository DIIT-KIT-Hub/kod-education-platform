using ODC.Modules.Notifications.Notifications.Domain;

namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// The one place that says which category a kind of notification belongs to. A new kind is written here (a test fails until it
/// is); meanwhile it is put by its name, a document's request to do something among the actions, so nothing urgent waits for
/// a digest by accident.
/// </summary>
internal static class NotificationCategories
{
    /// <summary>
    /// The decisions.
    /// </summary>
    private static readonly Dictionary<NotificationKind, NotificationCategory> Decided = new()
    {
        [NotificationKind.DocumentToSign] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentSigned] = NotificationCategory.DocumentsProgress,
        [NotificationKind.DocumentRejected] = NotificationCategory.DocumentsProgress,
        [NotificationKind.ChatMessage] = NotificationCategory.Chats,
        [NotificationKind.NewsReply] = NotificationCategory.News,
        [NotificationKind.TicketCreated] = NotificationCategory.Requests,
        [NotificationKind.TicketReply] = NotificationCategory.Requests,
        [NotificationKind.TicketStatusChanged] = NotificationCategory.Requests,
        [NotificationKind.TicketAssigned] = NotificationCategory.Requests,
        [NotificationKind.DocumentToApprove] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentToAcknowledge] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentForInformation] = NotificationCategory.DocumentsProgress,
        [NotificationKind.DocumentApproved] = NotificationCategory.DocumentsProgress,
        [NotificationKind.DocumentComment] = NotificationCategory.DocumentsProgress,
        [NotificationKind.DocumentDeadlineSoon] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentOverdue] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentOverdueForAuthor] = NotificationCategory.DocumentsProgress,
        [NotificationKind.DocumentDeadlineMoved] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentTaskDone] = NotificationCategory.DocumentsProgress,
        [NotificationKind.DocumentStepUnfilled] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentToAcquaint] = NotificationCategory.DocumentsAction,
        [NotificationKind.AcquaintanceOverdue] = NotificationCategory.DocumentsAction,
        [NotificationKind.ResolutionAssigned] = NotificationCategory.DocumentsAction,
        [NotificationKind.ResolutionReported] = NotificationCategory.DocumentsAction,
        [NotificationKind.ResolutionReturned] = NotificationCategory.DocumentsAction,
        [NotificationKind.ResolutionDone] = NotificationCategory.DocumentsProgress,
        [NotificationKind.ResolutionDueSoon] = NotificationCategory.DocumentsAction,
        [NotificationKind.ResolutionOverdue] = NotificationCategory.DocumentsAction,
        [NotificationKind.ResolutionOverdueForAuthor] = NotificationCategory.DocumentsProgress,
        [NotificationKind.ResolutionDueMoved] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentToSeal] = NotificationCategory.DocumentsAction,
        [NotificationKind.ContractExpiring] = NotificationCategory.DocumentsAction,
        [NotificationKind.ContractNoticeDeadline] = NotificationCategory.DocumentsAction,
        [NotificationKind.ContractExpired] = NotificationCategory.DocumentsAction,
        [NotificationKind.AbsenceRecorded] = NotificationCategory.DocumentsAction,
        [NotificationKind.SubstituteAppointed] = NotificationCategory.DocumentsAction,
        [NotificationKind.DocumentAnnulled] = NotificationCategory.DocumentsProgress,
        [NotificationKind.AppealAssigned] = NotificationCategory.DocumentsAction,
        [NotificationKind.AppealDueSoon] = NotificationCategory.DocumentsAction,
        [NotificationKind.AppealOverdue] = NotificationCategory.DocumentsAction,
        [NotificationKind.AppealToReturn] = NotificationCategory.DocumentsAction,
        [NotificationKind.AppealFirstReview] = NotificationCategory.DocumentsAction,
        [NotificationKind.AppealExtensionNotice] = NotificationCategory.DocumentsAction,
        [NotificationKind.ExportReady] = NotificationCategory.Exchange,
        [NotificationKind.ExportFailed] = NotificationCategory.Exchange,
        [NotificationKind.ImportReady] = NotificationCategory.Exchange,
        [NotificationKind.ImportFinished] = NotificationCategory.Exchange,
        [NotificationKind.ImportFailed] = NotificationCategory.Exchange,
        [NotificationKind.DealJoined] = NotificationCategory.Deals,
        [NotificationKind.DealDocumentAdded] = NotificationCategory.Deals,
        [NotificationKind.DealOfferMade] = NotificationCategory.Deals,
        [NotificationKind.DealOfferAccepted] = NotificationCategory.Deals,
        [NotificationKind.DealOfferDeclined] = NotificationCategory.Deals,
    };

    /// <summary>
    /// Gets the kinds somebody decided about.
    /// </summary>
    public static IReadOnlyCollection<NotificationKind> DecidedKinds => Decided.Keys;

    /// <summary>
    /// The category of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>Its category.</returns>
    public static NotificationCategory Of(NotificationKind kind)
        => Decided.TryGetValue(kind, out var category) ? category : ByName(kind.ToString());

    /// <summary>
    /// The category of a kind nobody decided about yet, by its name: <c>DocumentTo…</c> asks for something, every other
    /// document kind (and whatever is unknown) tells of a progress.
    /// </summary>
    /// <param name="name">The name of the kind.</param>
    /// <returns>The category.</returns>
    internal static NotificationCategory ByName(string name)
    {
        ReadOnlySpan<(string Prefix, NotificationCategory Category)> prefixes =
        [
            ("DocumentTo", NotificationCategory.DocumentsAction),
            ("Chat", NotificationCategory.Chats),
            ("News", NotificationCategory.News),
            ("Ticket", NotificationCategory.Requests),
            ("Export", NotificationCategory.Exchange),
            ("Import", NotificationCategory.Exchange),
            ("Deal", NotificationCategory.Deals),
        ];
        foreach (var (prefix, category) in prefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return category;
            }
        }

        return NotificationCategory.DocumentsProgress;
    }
}
