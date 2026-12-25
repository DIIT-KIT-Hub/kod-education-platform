namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// A unit whose documents, and those of the units under it, a journal takes.
/// </summary>
public sealed class RegistrationJournalUnit
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RegistrationJournalUnit"/> class.
    /// </summary>
    /// <param name="journalId">The journal.</param>
    /// <param name="unitId">The unit.</param>
    public RegistrationJournalUnit(Guid journalId, Guid unitId)
    {
        JournalId = journalId;
        UnitId = unitId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistrationJournalUnit"/> class for EF Core materialization.
    /// </summary>
    private RegistrationJournalUnit()
    {
    }

    /// <summary>
    /// Gets the journal.
    /// </summary>
    public Guid JournalId { get; private set; }

    /// <summary>
    /// Gets the unit.
    /// </summary>
    public Guid UnitId { get; private set; }
}
