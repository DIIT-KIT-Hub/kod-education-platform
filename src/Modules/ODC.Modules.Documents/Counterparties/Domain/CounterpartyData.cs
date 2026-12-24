namespace ODC.Modules.Documents.Counterparties.Domain;

/// <summary>
/// Everything a counterparty is made of, as it was typed.
/// </summary>
/// <param name="Kind">Who the counterparty is.</param>
/// <param name="Name">The full name.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Code">The code: ЄДРПОУ of a legal entity, else the taxpayer number.</param>
/// <param name="Address">The address.</param>
/// <param name="Note">The note.</param>
/// <param name="Contacts">The contacts in their order.</param>
public sealed record CounterpartyData(
    CounterpartyKind Kind,
    string Name,
    string? ShortName,
    string? Code,
    string? Address,
    string? Note,
    IReadOnlyList<CounterpartyContactData> Contacts)
{
    /// <summary>
    /// A code is personal data for a person: the record is never printed with it.
    /// </summary>
    /// <returns>Who the counterparty is and its name.</returns>
    public override string ToString() => $"{Kind} «{Name}»";
}
