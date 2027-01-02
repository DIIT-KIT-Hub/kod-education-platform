using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.DeclineDealRoomOffer;

/// <summary>
/// Declines an offered file, which is deleted.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="OfferId">The offer.</param>
/// <param name="Reason">Why; the one who offered the file reads it.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record DeclineDealRoomOfferCommand(Guid RoomId, Guid OfferId, string Reason) : ICommand<Result>;
