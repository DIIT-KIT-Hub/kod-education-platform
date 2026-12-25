namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// One change of the terms of a completed contract.
/// </summary>
/// <param name="ChangedAt">When.</param>
/// <param name="ChangedBy">Who changed them, or <see langword="null"/> for an automatic prolongation.</param>
/// <param name="Basis">The supplementary agreement it comes from, if the user sees it.</param>
/// <param name="Fields">What changed.</param>
public sealed record ContractChangeDto(DateTimeOffset ChangedAt, string? ChangedBy, ContractSupplementDto? Basis, IReadOnlyList<ContractFieldChangeDto> Fields);
