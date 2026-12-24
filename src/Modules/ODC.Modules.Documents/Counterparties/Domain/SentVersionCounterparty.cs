using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Counterparties.Domain;

/// <summary>
/// A counterparty a <see cref="SentVersion"/> names.
/// </summary>
public sealed class SentVersionCounterparty : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersionCounterparty"/> class.
    /// </summary>
    /// <param name="sentVersionId">The sent version.</param>
    /// <param name="counterpartyId">The counterparty.</param>
    internal SentVersionCounterparty(Guid sentVersionId, Guid counterpartyId)
    {
        SentVersionId = sentVersionId;
        CounterpartyId = counterpartyId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersionCounterparty"/> class for EF Core materialization.
    /// </summary>
    private SentVersionCounterparty()
    {
    }

    /// <summary>
    /// Gets the identifier of the sent version.
    /// </summary>
    public Guid SentVersionId { get; private set; }

    /// <summary>
    /// Gets the counterparty.
    /// </summary>
    public Guid CounterpartyId { get; private set; }

    /// <summary>
    /// Gets the counterparty itself.
    /// </summary>
    public Counterparty? Counterparty { get; private set; }
}
