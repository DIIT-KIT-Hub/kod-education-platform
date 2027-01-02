namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What the notifications about a deal room need to know of it. No title of a document and no name of a file is among it.
/// </summary>
/// <param name="Name">The name of the room.</param>
/// <param name="Members">The people who may open the room now, its leads among them.</param>
/// <param name="Leads">Those of them who lead it.</param>
/// <param name="HasPendingOffers">Whether an offered file waits for a decision.</param>
public sealed record DealRoomFactsDto(string Name, IReadOnlyList<Guid> Members, IReadOnlyList<Guid> Leads, bool HasPendingOffers);
