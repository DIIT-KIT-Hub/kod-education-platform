namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// Whether a person of a round acknowledged the document.
/// </summary>
public enum AcquaintanceEntryState
{
    /// <summary>Not yet.</summary>
    Pending = 0,

    /// <summary>They confirmed that they have read it.</summary>
    Acknowledged = 1,
}
