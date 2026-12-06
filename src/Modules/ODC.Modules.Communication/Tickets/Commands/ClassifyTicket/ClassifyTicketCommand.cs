using ODC.Modules.Communication.Tickets.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Commands.ClassifyTicket;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The ticket.</param>
/// <param name="Category">The kind of request.</param>
/// <param name="Priority">The urgency.</param>
[RequirePermission(Permissions.Tickets.Manage)]
public sealed record ClassifyTicketCommand(Guid Id, TicketCategory Category, TicketPriority Priority) : ICommand<Result>;
