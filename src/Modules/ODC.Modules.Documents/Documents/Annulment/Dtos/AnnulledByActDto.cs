namespace ODC.Modules.Documents.Documents.Annulment.Dtos;

/// <summary>
/// The document an act of annulment is about, as the card of the act names it.
/// </summary>
/// <param name="Id">The document, when the user sees it.</param>
/// <param name="RegistrationNumber">Its registration number, which the act itself tells; <see langword="null"/> without one, or
/// once the document was destroyed.</param>
/// <param name="IsAnnulled">Whether this act annulled it.</param>
public sealed record AnnulledByActDto(Guid? Id, string? RegistrationNumber, bool IsAnnulled);
