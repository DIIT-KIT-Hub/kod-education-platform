using ODC.Modules.Documents.Deals.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomOffers;

/// <summary>
/// A file offered in a deal room.
/// </summary>
/// <param name="Id">The offer.</param>
/// <param name="FileName">The name of the file.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="State">What became of it.</param>
/// <param name="SubmittedBy">Who offered it.</param>
/// <param name="SubmittedAt">When.</param>
/// <param name="ExpiresAt">When it is deleted without a decision; only of one that waits.</param>
/// <param name="DecidedBy">Who decided.</param>
/// <param name="DecidedAt">When it was decided.</param>
/// <param name="Reason">Why it was declined: told to the leads and to the one who offered it.</param>
/// <param name="DocumentId">The document made of it, when the user may open it.</param>
/// <param name="CanDownload">Whether the user may download the file.</param>
/// <param name="CanDecline">Whether the user may decline it.</param>
/// <param name="CanAccept">Whether the user may make a document of it.</param>
public sealed record DealRoomOfferDto(
    Guid Id,
    string FileName,
    long Size,
    DealOfferState State,
    UserRefDto SubmittedBy,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? ExpiresAt,
    UserRefDto? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? Reason,
    Guid? DocumentId,
    bool CanDownload,
    bool CanDecline,
    bool CanAccept);
