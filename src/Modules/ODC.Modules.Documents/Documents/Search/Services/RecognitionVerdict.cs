namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// What came of a scan given to the recognition.
/// </summary>
internal enum RecognitionVerdict
{
    /// <summary>Its words were read, though there may be none.</summary>
    Recognized,

    /// <summary>It cannot be read, however often it is sent.</summary>
    Refused,

    /// <summary>The service has too much to do.</summary>
    Busy,

    /// <summary>The service does not answer, not in time, or not as it should.</summary>
    Unavailable,
}
