using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.DownloadDealRoomOffer;

/// <summary>
/// The file of an offer that waits for a decision.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="OfferId">The offer.</param>
[NoPermission("the leads of the room and the member who offered the file; the handler checks it")]
public sealed record DownloadDealRoomOfferQuery(Guid RoomId, Guid OfferId) : IQuery<Result<DownloadableFile>>;
