using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.AcceptDealRoomOffer;

/// <summary>
/// Makes a draft document of the user's organization of an offered file and puts it into the room.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="OfferId">The offer.</param>
/// <param name="Title">The title of the document.</param>
/// <param name="DocumentTypeId">Its type.</param>
/// <param name="OrganizationUnitId">The unit it is written in.</param>
/// <param name="Fields">The own fields of the type.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record AcceptDealRoomOfferCommand(
    Guid RoomId,
    Guid OfferId,
    string Title,
    Guid DocumentTypeId,
    Guid OrganizationUnitId,
    IReadOnlyList<DocumentFieldInput>? Fields = null) : ICommand<Result<Guid>>;
