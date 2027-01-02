namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocuments;

/// <summary>
/// The documents of a deal room the user sees.
/// </summary>
/// <param name="Items">The documents in the order of the room.</param>
/// <param name="HiddenCount">How many more the room holds that the user does not see (drafts of others); told only to whoever changes the room.</param>
public sealed record DealRoomDocumentsDto(IReadOnlyList<DealRoomDocumentDto> Items, int HiddenCount);
