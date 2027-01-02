using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocumentCandidates;

/// <summary>
/// A document the user may put into a deal room.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RegistrationNumber">Its number.</param>
/// <param name="Title">Its title.</param>
/// <param name="Status">Where it is in its life.</param>
/// <param name="CreatedAt">When it was created.</param>
public sealed record DealRoomDocumentCandidateDto(Guid DocumentId, string? RegistrationNumber, string Title, DocumentStatus Status, DateTimeOffset CreatedAt);
