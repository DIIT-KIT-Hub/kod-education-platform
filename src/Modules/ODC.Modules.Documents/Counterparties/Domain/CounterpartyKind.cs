namespace ODC.Modules.Documents.Counterparties.Domain;

/// <summary>
/// Who a counterparty is, which decides the code it is known by.
/// </summary>
public enum CounterpartyKind
{
    /// <summary>
    /// A legal entity, known by its code of ЄДРПОУ.
    /// </summary>
    LegalEntity,

    /// <summary>
    /// A natural person who is an entrepreneur (ФОП), known by the taxpayer number.
    /// </summary>
    Entrepreneur,

    /// <summary>
    /// A person; the taxpayer number is optional.
    /// </summary>
    Individual,
}
