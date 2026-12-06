using ODC.Modules.Communication.Tickets.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// All requests (handlers only).
/// </summary>
[RequirePermission(Permissions.Tickets.Manage)]
public sealed record ListAllTicketsQuery : TicketQuery, IQuery<Result<PagedResult<TicketListItemDto>>>;
