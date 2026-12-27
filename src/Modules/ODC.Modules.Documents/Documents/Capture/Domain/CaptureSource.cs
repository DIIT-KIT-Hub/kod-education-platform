namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// Where the text the values were looked for in comes from.
/// </summary>
public enum CaptureSource
{
    /// <summary>The file's own text.</summary>
    FileText = 1,

    /// <summary>The words recognized in a scan: they may hold mistakes.</summary>
    Recognized = 2,
}
