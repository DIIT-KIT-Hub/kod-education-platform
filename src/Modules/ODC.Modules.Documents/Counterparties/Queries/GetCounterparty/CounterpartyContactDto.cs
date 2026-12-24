namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterparty;

/// <summary>
/// A contact of a counterparty.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="FullName">The person's full name.</param>
/// <param name="Position">Their position.</param>
/// <param name="Email">Their e-mail address.</param>
/// <param name="Phone">Their phone.</param>
/// <param name="Note">A note.</param>
public sealed record CounterpartyContactDto(Guid Id, string FullName, string? Position, string? Email, string? Phone, string? Note);
