namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// What becomes of an upload the configured scanner could not scan.
/// </summary>
public enum UnscannedUploads
{
    /// <summary>Refused with 503 <c>scanner_unavailable</c>: nothing unscanned is stored.</summary>
    Refuse,

    /// <summary>Stored, audited as <c>storage.upload-not-scanned</c> and logged.</summary>
    Accept,
}
