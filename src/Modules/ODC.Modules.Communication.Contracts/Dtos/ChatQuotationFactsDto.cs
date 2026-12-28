namespace ODC.Modules.Communication.Contracts.Dtos;

/// <summary>
/// A chat message as it is now, for the notifications that quote it, and who may still read it (review R4-D01).
/// </summary>
/// <param name="Text">The visible text (empty of a deleted message or one of files alone).</param>
/// <param name="Readers">The members of the chat who hear of it now; whoever was taken out of it, left the organization or
/// may no longer use chats is not among them.</param>
public sealed record ChatQuotationFactsDto(string Text, IReadOnlyList<Guid> Readers);
