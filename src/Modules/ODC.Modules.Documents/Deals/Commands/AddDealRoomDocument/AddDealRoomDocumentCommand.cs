using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;

/// <summary>
/// Puts a document into a deal room, which opens it to the members for reading.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="ShowsDraft">Whether the members see it while it is a draft nobody sent.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record AddDealRoomDocumentCommand(Guid RoomId, Guid DocumentId, bool ShowsDraft = false) : ICommand<Result>;
