namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// Whether a round of acquaintance still asks people.
/// </summary>
public enum AcquaintanceRoundState
{
    /// <summary>The people it names are asked and see the document.</summary>
    Open = 0,

    /// <summary>Nobody is asked any more: whoever has not acknowledged the document lost the access the round gave.</summary>
    Closed = 1,
}
