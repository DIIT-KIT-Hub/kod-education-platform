using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.RemoveDealRoomDocument;

/// <summary>
/// Takes a document out of a deal room: the room shows it to nobody any more.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="DocumentId">The document.</param>
[NoPermission("the leads of the room and whoever manages the document; the handler checks it")]
public sealed record RemoveDealRoomDocumentCommand(Guid RoomId, Guid DocumentId) : ICommand<Result>;
