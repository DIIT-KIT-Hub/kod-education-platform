using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Tickets.Domain;

namespace ODC.Modules.Communication.Tickets.Commands.ClassifyTicket;

/// <summary>
/// Body of <c>PUT /api/v1/tickets/{id}/classification</c>.
/// </summary>
/// <param name="Category">What the request is about.</param>
/// <param name="Priority">How urgent it is.</param>
public sealed record TicketClassificationRequestDto([Display(Name = "Категорія")][Required] TicketCategory? Category, [Display(Name = "Пріоритет")][Required] TicketPriority? Priority);
