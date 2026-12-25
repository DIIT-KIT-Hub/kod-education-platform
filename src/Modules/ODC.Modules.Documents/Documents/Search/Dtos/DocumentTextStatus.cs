namespace ODC.Modules.Documents.Documents.Search.Dtos;

/// <summary>
/// Whether the text of a document's file can be searched.
/// </summary>
public enum DocumentTextStatus
{
    /// <summary>The file is not read yet.</summary>
    Pending,

    /// <summary>The text is indexed.</summary>
    Indexed,

    /// <summary>The file has no text (a scan, a drawing).</summary>
    NoText,

    /// <summary>The text of files of this type is not read.</summary>
    Unsupported,

    /// <summary>The text could not be read.</summary>
    Failed,
}
