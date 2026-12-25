namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What other modules may know of a contract in force.
/// </summary>
/// <param name="RegistrationNumber">The number of its document.</param>
/// <param name="Title">The title of its document.</param>
/// <param name="EndsOn">The last day.</param>
/// <param name="NoticeOn">The last day to refuse the automatic prolongation.</param>
/// <param name="Keepers">The responsible person and the author, those who still work in the organization.</param>
public sealed record ContractFactsDto(string? RegistrationNumber, string Title, DateOnly? EndsOn, DateOnly? NoticeOn, IReadOnlyList<Guid> Keepers);
