using ODC.Modules.Communication.Tickets.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Queries.GetTicketHistory;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The ticket.</param>
/// <param name="Before">The entry of the history the part ends before.</param>
[NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
public sealed record GetTicketHistoryQuery(Guid Id, Guid Before) : IQuery<Result<TicketHistoryDto>>;
