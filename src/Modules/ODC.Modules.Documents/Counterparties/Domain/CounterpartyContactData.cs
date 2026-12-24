namespace ODC.Modules.Documents.Counterparties.Domain;

/// <summary>
/// What a contact of a counterparty is made of, as it was typed or read from a file.
/// </summary>
/// <param name="FullName">The person's full name.</param>
/// <param name="Position">Their position.</param>
/// <param name="Email">Their e-mail address.</param>
/// <param name="Phone">Their phone.</param>
/// <param name="Note">A note.</param>
public sealed record CounterpartyContactData(string? FullName, string? Position, string? Email, string? Phone, string? Note);
