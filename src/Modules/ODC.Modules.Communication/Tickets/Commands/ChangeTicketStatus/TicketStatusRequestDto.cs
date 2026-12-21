using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Contracts.Dtos;

namespace ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;

/// <summary>
/// Body of <c>PUT /api/v1/tickets/{id}/status</c>.
/// </summary>
/// <param name="Status">The new state.</param>
public sealed record TicketStatusRequestDto([Display(Name = "Статус")][Required] TicketStatus? Status);
