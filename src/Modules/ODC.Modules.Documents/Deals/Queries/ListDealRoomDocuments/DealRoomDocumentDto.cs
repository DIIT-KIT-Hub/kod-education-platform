using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocuments;

/// <summary>
/// A document of a deal room, as the user sees it.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RegistrationNumber">Its number.</param>
/// <param name="Title">Its title.</param>
/// <param name="Type">Its type.</param>
/// <param name="Status">Where it is in its life.</param>
/// <param name="AnnexCount">How many annexes it has.</param>
/// <param name="SubmittedAt">When it was last sent; <see langword="null"/> for a draft.</param>
/// <param name="AwaitedRole">What it waits for from the user now, or <see langword="null"/>.</param>
/// <param name="AddedBy">Who put it into the room.</param>
/// <param name="AddedAt">When.</param>
/// <param name="Position">Its place in the room.</param>
/// <param name="ShowsDraft">Whether the members see it while it is a draft nobody sent.</param>
/// <param name="CanShowDraft">Whether the user decides that.</param>
/// <param name="CanRemove">Whether the user may take it out of the room.</param>
public sealed record DealRoomDocumentDto(
    Guid DocumentId,
    string? RegistrationNumber,
    string Title,
    DocumentTypeRefDto Type,
    DocumentStatus Status,
    int AnnexCount,
    DateTimeOffset? SubmittedAt,
    ParticipantRole? AwaitedRole,
    UserRefDto AddedBy,
    DateTimeOffset AddedAt,
    int Position,
    bool ShowsDraft,
    bool CanShowDraft,
    bool CanRemove);
