using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;

/// <summary>
/// A counterparty in a picker.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Kind">Who it is.</param>
/// <param name="Name">The full name.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Code">The code; a taxpayer number is whole only for whoever keeps the directory.</param>
public sealed record CounterpartyOptionDto(Guid Id, CounterpartyKind Kind, string Name, string? ShortName, string? Code);
