namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// Whom a document waits for now and by when, for the reminders about it.
/// </summary>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="AuthorId">The author.</param>
/// <param name="AuthorSeesIt">Whether the author still sees it (not when they left the organization).</param>
/// <param name="DueAt">The deadline of the present stage, if it has one.</param>
/// <param name="Waiting">The participants it waits for and who see it; nobody once it is not on its route.</param>
/// <param name="Substitutes">Who stands in for them today.</param>
public sealed record DocumentDeadlineFactsDto(
    string? RegistrationNumber,
    string Title,
    Guid AuthorId,
    bool AuthorSeesIt,
    DateTimeOffset? DueAt,
    IReadOnlyList<Guid> Waiting,
    IReadOnlyList<DocumentSubstituteDto>? Substitutes = null);
