using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Counterparties.Domain;

/// <summary>
/// A counterparty a document names.
/// </summary>
public sealed class DocumentCounterparty : Entity
{
    /// <summary>
    /// How many counterparties a document may name.
    /// </summary>
    public const int MaxPerDocument = 10;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentCounterparty"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="counterpartyId">The counterparty.</param>
    internal DocumentCounterparty(Guid documentId, Guid counterpartyId)
    {
        DocumentId = documentId;
        CounterpartyId = counterpartyId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentCounterparty"/> class for EF Core materialization.
    /// </summary>
    private DocumentCounterparty()
    {
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the counterparty.
    /// </summary>
    public Guid CounterpartyId { get; private set; }

    /// <summary>
    /// Gets the counterparty itself.
    /// </summary>
    public Counterparty? Counterparty { get; private set; }

    /// <summary>
    /// Takes each of the chosen counterparties once.
    /// </summary>
    /// <param name="counterparties">The counterparties as they were sent.</param>
    /// <returns>The counterparties to keep.</returns>
    /// <exception cref="DomainException">There are too many.</exception>
    public static IReadOnlyList<Guid> Read(IReadOnlyList<Guid> counterparties)
    {
        ArgumentNullException.ThrowIfNull(counterparties);
        var kept = counterparties.Distinct().ToList();
        return kept.Count > MaxPerDocument
            ? throw new DomainException(Texts.T("Документ може мати не більше {0} контрагентів.", MaxPerDocument))
            : kept;
    }
}
