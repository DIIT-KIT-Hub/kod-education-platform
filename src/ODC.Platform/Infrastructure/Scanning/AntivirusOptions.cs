using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// The malware scanner of the uploads (section <c>Storage:Antivirus</c>): a ClamAV daemon reached over TCP. Its protocol
/// has neither encryption nor a sign-in, so it belongs on this machine or in a private network.
/// </summary>
public sealed class AntivirusOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Storage:Antivirus";

    /// <summary>
    /// Gets or sets the host name or address of the daemon; empty turns the scanning off.
    /// </summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets its TCP port.
    /// </summary>
    [Range(1, 65_535)]
    public int Port { get; set; } = 3310;

    /// <summary>
    /// Gets or sets how many seconds one scan may take: the connection, the file and the answer together.
    /// </summary>
    [Range(5, 300)]
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many files this server has scanned at once; the others wait for their turn.
    /// </summary>
    [Range(1, 256)]
    public int MaxConcurrentScans { get; set; } = 4;

    /// <summary>
    /// Gets or sets the largest file sent to the scanner, in megabytes. A larger one counts as not scanned. Not below the
    /// largest upload of the cabinet and not above the daemon's own <c>StreamMaxLength</c>.
    /// </summary>
    [Range(1, 4_096)]
    public int MaxScanMegabytes { get; set; } = 100;

    /// <summary>
    /// Gets or sets what becomes of an upload that could not be scanned.
    /// </summary>
    public UnscannedUploads WhenUnavailable { get; set; } = UnscannedUploads.Refuse;

    /// <summary>
    /// Gets or sets how many days old the signatures of the scanner may be before the readiness is degraded and a warning
    /// logged; 0 turns the check off. It refuses no upload.
    /// </summary>
    [Range(0, 365)]
    public int MaxSignatureAgeDays { get; set; } = 7;

    /// <summary>
    /// Gets a value indicating whether a scanner is configured.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);

    /// <summary>
    /// Gets the largest file sent to the scanner, in bytes.
    /// </summary>
    internal long MaxScanBytes => MaxScanMegabytes * 1024L * 1024;
}
