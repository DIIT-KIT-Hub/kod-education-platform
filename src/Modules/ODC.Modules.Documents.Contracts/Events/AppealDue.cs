using ODC.Modules.Documents.Contracts.Dtos;
using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// It is time to remind of a deadline of a citizen's appeal (each of them once a day at most).
/// </summary>
/// <param name="AppealId">The appeal.</param>
/// <param name="Subject">Which deadline. A message written before there were several names none: it is about the answer.</param>
[IntegrationEvent("documents.appeal-due")]
public sealed record AppealDue(Guid AppealId, AppealDueSubject Subject = AppealDueSubject.Answer) : IIntegrationEvent;
