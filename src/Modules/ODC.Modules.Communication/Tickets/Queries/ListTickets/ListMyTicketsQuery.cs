using ODC.Modules.Communication.Tickets.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// The current user's requests.
/// </summary>
[NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
public sealed record ListMyTicketsQuery : TicketQuery, IQuery<PagedResult<TicketListItemDto>>;
