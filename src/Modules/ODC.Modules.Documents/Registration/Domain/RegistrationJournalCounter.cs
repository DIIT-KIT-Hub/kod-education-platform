using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// The last number a journal gave in a year. One statement in the transaction that registers moves it, so parallel
/// registrations wait for each other and a refused one leaves no gap; the index itself is in the registration.
/// </summary>
[AuditIgnore]
public sealed class RegistrationJournalCounter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RegistrationJournalCounter"/> class for EF Core materialization.
    /// </summary>
    private RegistrationJournalCounter()
    {
    }

    /// <summary>
    /// Gets the journal.
    /// </summary>
    public Guid JournalId { get; private set; }

    /// <summary>
    /// Gets the Kyiv year.
    /// </summary>
    public int Year { get; private set; }

    /// <summary>
    /// Gets the last number given.
    /// </summary>
    public long LastNumber { get; private set; }
}
