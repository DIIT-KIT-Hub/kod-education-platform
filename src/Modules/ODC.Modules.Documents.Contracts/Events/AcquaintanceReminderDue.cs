using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// It is time to remind the people of a round who have not acknowledged the document (once a day at most). Whoever does so
/// before the event is delivered is reminded of nothing.
/// </summary>
/// <param name="RoundId">The round.</param>
/// <param name="AddedBefore">Only people added before this moment: the others have just been told.</param>
[IntegrationEvent("documents.acquaintance-reminder-due")]
public sealed record AcquaintanceReminderDue(Guid RoundId, DateTimeOffset AddedBefore) : IIntegrationEvent;
