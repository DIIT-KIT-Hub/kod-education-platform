using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Counterparties.Commands.SetCounterpartyStatus;

/// <summary>
/// Body of <c>PUT /api/v1/counterparties/{id}/status</c>.
/// </summary>
/// <param name="IsActive">Whether the counterparty is offered to the authors.</param>
public sealed record CounterpartyStatusRequestDto([Display(Name = "Статус")][Required] bool? IsActive);
