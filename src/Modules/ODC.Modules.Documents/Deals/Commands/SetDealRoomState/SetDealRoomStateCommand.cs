using ODC.Modules.Documents.Deals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.SetDealRoomState;

/// <summary>
/// Closes a deal room, opens it again or puts it into the archive.
/// </summary>
/// <param name="Id">The room.</param>
/// <param name="State">The state.</param>
/// <param name="Revision">The revision that was shown; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record SetDealRoomStateCommand(Guid Id, DealRoomState State, string? Revision = null) : ICommand<Result>;
