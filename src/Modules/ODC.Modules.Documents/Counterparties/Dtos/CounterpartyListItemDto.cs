using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Dtos;

/// <summary>
/// A counterparty in the directory.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Kind">Who it is.</param>
/// <param name="Name">The full name.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Code">The code; a taxpayer number is whole only for whoever keeps the directory.</param>
/// <param name="IsActive">Whether it is offered to authors.</param>
/// <param name="ContactCount">How many contacts it has.</param>
public sealed record CounterpartyListItemDto(Guid Id, CounterpartyKind Kind, string Name, string? ShortName, string? Code, bool IsActive, int ContactCount);
