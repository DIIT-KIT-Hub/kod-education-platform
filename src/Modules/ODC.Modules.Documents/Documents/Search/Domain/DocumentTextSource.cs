namespace ODC.Modules.Documents.Documents.Search.Domain;

/// <summary>
/// Where the text of a file comes from.
/// </summary>
public enum DocumentTextSource
{
    /// <summary>The file holds it.</summary>
    Extracted,

    /// <summary>It was recognized in a scan, so it may hold mistakes.</summary>
    Recognized,
}
