using ODC.Modules.Communication.Tickets.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Queries.GetTicket;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The ticket.</param>
[NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
public sealed record GetTicketQuery(Guid Id) : IQuery<Result<TicketDetailsDto>>;
