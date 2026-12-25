using ODC.Modules.Documents.Registration.Dtos;

namespace ODC.Modules.Documents.Registration.Queries.GetDocumentRegistration;

/// <summary>
/// The registration of a document, for its card.
/// </summary>
/// <param name="Registration">What the journal says, or <see langword="null"/> while no journal holds it.</param>
/// <param name="Awaits">Whether its route is over and it waits for its number.</param>
/// <param name="CanRegister">Whether the user may register it.</param>
/// <param name="CanChange">Whether the user may correct what the journal says.</param>
/// <param name="Journals">The journals it may be registered in (empty for whoever may not register it).</param>
/// <param name="SuggestedJournalId">The journal of its type, if it is one of them.</param>
public sealed record DocumentRegistrationStateDto(
    RegistrationDetailsDto? Registration,
    bool Awaits,
    bool CanRegister,
    bool CanChange,
    IReadOnlyList<RegistrationJournalOptionDto> Journals,
    Guid? SuggestedJournalId);
