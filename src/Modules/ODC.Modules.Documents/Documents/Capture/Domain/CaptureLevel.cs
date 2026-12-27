namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// How much speaks for a proposal. There is no percentage: a rule has none, and an invented number would be trusted.
/// </summary>
public enum CaptureLevel
{
    /// <summary>A second, independent sign agrees: a check digit beside its name, or the amount written in words.</summary>
    Reliable = 1,

    /// <summary>The value stands where such a value stands; nothing else confirms it.</summary>
    Check = 2,

    /// <summary>Only the form fits, or several values fit equally.</summary>
    Possible = 3,
}
