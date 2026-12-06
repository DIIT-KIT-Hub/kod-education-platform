using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Commands.AssignTicket;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The ticket.</param>
/// <param name="AssigneeId">The handler, or <see langword="null"/> to release the request.</param>
[RequirePermission(Permissions.Tickets.Manage)]
public sealed record AssignTicketCommand(Guid Id, Guid? AssigneeId) : ICommand<Result>;
