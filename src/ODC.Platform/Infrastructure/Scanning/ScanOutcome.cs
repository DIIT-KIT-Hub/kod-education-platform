namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// What a malware scanner says of a file.
/// </summary>
public enum ScanOutcome
{
    /// <summary>The scanner read the whole file and found nothing.</summary>
    Clean,

    /// <summary>The scanner found malware.</summary>
    Infected,

    /// <summary>The file was not scanned: no scanner answered, or it did not read the whole file.</summary>
    Unavailable,
}
