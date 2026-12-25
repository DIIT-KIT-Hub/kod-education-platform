namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A document that waits for a position or a group nobody can act for.
/// </summary>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="People">Who can do something about it and sees the document: its author and those who manage it.</param>
public sealed record DocumentUnfilledFactsDto(string? RegistrationNumber, string Title, IReadOnlyList<Guid> People);
