namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// What became of the reading of a file. None is an error: the card is filled in by hand then.
/// </summary>
public enum CaptureState
{
    /// <summary>The text was read.</summary>
    Read = 1,

    /// <summary>The file has no text.</summary>
    NoText = 2,

    /// <summary>The file is a scan the cabinet can have recognized when asked to.</summary>
    NeedsRecognition = 3,

    /// <summary>Files of this type are not read.</summary>
    Unsupported = 4,

    /// <summary>The text could not be read, or not in time.</summary>
    Failed = 5,
}
