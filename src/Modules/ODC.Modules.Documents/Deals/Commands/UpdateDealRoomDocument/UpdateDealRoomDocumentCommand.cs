using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.UpdateDealRoomDocument;

/// <summary>
/// Shows or hides the draft of a document in a deal room, or moves it among the others.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="ShowsDraft">Whether the members see its draft; <see langword="null"/> leaves it.</param>
/// <param name="Position">Its place; <see langword="null"/> leaves it.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record UpdateDealRoomDocumentCommand(Guid RoomId, Guid DocumentId, bool? ShowsDraft, int? Position) : ICommand<Result>;
