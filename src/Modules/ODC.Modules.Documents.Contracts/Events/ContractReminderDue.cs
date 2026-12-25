using ODC.Modules.Documents.Contracts.Dtos;
using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// It is time to remind the keepers of a contract of its term. A contract changed or closed before the event is delivered is
/// reminded of no more: the reaction compares the day.
/// </summary>
/// <param name="DocumentId">The contract's document.</param>
/// <param name="Day">The end of the contract, or the last day to refuse its prolongation.</param>
/// <param name="Reminder">What about.</param>
[IntegrationEvent("documents.contract-reminder-due")]
public sealed record ContractReminderDue(Guid DocumentId, DateOnly Day, ContractReminder Reminder) : IIntegrationEvent;
