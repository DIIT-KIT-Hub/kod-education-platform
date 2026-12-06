using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Models;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// The people who handle requests (assignee choices).
/// </summary>
[RequirePermission(Permissions.Tickets.Manage)]
public sealed record ListTicketHandlersQuery : IQuery<Result<IReadOnlyList<UserRefDto>>>;
