namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// When a document of a type gets its number.
/// </summary>
public enum DocumentNumbering
{
    /// <summary>
    /// At once, as the document is created.
    /// </summary>
    OnCreation = 0,

    /// <summary>
    /// When it is registered in a journal: as its route ends, or earlier by a registrar. Until then it has none.
    /// </summary>
    OnRegistration = 1,
}
