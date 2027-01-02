using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.OfferDealRoomFile;

/// <summary>
/// Offers a file in a deal room. It becomes a document only when a lead accepts it.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="File">The file.</param>
[NoPermission("the members of the room, guests too; the handler checks it")]
public sealed record OfferDealRoomFileCommand(Guid RoomId, FileUpload? File) : ICommand<Result<Guid>>;
