using ODC.Modules.Communication.Contracts.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The ticket.</param>
/// <param name="Status">The new state.</param>
[NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
public sealed record ChangeTicketStatusCommand(Guid Id, TicketStatus Status) : ICommand<Result>;
