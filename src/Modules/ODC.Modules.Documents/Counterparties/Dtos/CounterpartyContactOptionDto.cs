namespace ODC.Modules.Documents.Counterparties.Dtos;

/// <summary>
/// A contact of an active counterparty that has an e-mail address.
/// </summary>
/// <param name="Id">The identifier of the contact.</param>
/// <param name="CounterpartyId">The counterparty.</param>
/// <param name="CounterpartyName">The name of the counterparty.</param>
/// <param name="FullName">The person's full name.</param>
/// <param name="Position">Their position.</param>
/// <param name="Email">Their e-mail address.</param>
public sealed record CounterpartyContactOptionDto(Guid Id, Guid CounterpartyId, string CounterpartyName, string FullName, string? Position, string Email);
