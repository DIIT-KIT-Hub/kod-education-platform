namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What the notifications about a resolution need to know of it. Neither its text nor a report is among it.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RegistrationNumber">Its registration number.</param>
/// <param name="Title">Its title, as it was last sent while its author corrects it.</param>
/// <param name="AuthorId">Who wrote the resolution.</param>
/// <param name="AuthorWorksHere">Whether they still work in the organization.</param>
/// <param name="DueOn">The last day, in Kyiv time.</param>
/// <param name="IsActive">Whether it is being carried out and its document is open to its people.</param>
/// <param name="IsControlled">Whether its execution is watched.</param>
/// <param name="Waiting">The people it waits for a report of.</param>
/// <param name="Reported">The people whose reports wait for the author.</param>
/// <param name="People">Everybody it names.</param>
/// <param name="ResponsibleId">Who answers for it.</param>
/// <param name="Substitutes">Who stands in today for the people it waits for.</param>
/// <param name="WorkingDays">The working days left to the last day, or those it is overdue by.</param>
public sealed record ResolutionFactsDto(
    Guid DocumentId,
    string? RegistrationNumber,
    string Title,
    Guid AuthorId,
    bool AuthorWorksHere,
    DateOnly? DueOn,
    bool IsActive,
    bool IsControlled,
    IReadOnlyList<Guid> Waiting,
    IReadOnlyList<Guid> Reported,
    IReadOnlyList<Guid> People,
    Guid ResponsibleId,
    IReadOnlyList<DocumentSubstituteDto> Substitutes,
    int? WorkingDays);
