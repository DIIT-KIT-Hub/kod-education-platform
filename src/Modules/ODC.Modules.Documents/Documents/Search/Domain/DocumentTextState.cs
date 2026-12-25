namespace ODC.Modules.Documents.Documents.Search.Domain;

/// <summary>
/// What the full-text index made of a file.
/// </summary>
public enum DocumentTextState
{
    /// <summary>The text is indexed.</summary>
    Indexed,

    /// <summary>The file has no text (a scan, a drawing).</summary>
    NoText,

    /// <summary>The text of files of this type is not read.</summary>
    Unsupported,

    /// <summary>The text could not be read (<see cref="DocumentText.FailureCode"/>).</summary>
    Failed,
}
