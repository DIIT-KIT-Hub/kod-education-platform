namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// The answer of a malware scanner about one file.
/// </summary>
/// <param name="Outcome">What it says.</param>
/// <param name="Detail">The name of the found malware, or why the file was not scanned; for the log and the audit trail,
/// never for the person who sent the file.</param>
public sealed record ScanResult(ScanOutcome Outcome, string? Detail)
{
    /// <summary>
    /// Gets the answer about a file without malware.
    /// </summary>
    public static ScanResult Clean { get; } = new(ScanOutcome.Clean, null);

    /// <summary>
    /// The answer about a file with malware.
    /// </summary>
    /// <param name="signature">The name of the malware.</param>
    /// <returns>The result.</returns>
    public static ScanResult Infected(string signature) => new(ScanOutcome.Infected, signature);

    /// <summary>
    /// The answer about a file the scanner did not look through to its end.
    /// </summary>
    /// <param name="limit">The limit it met, as the scanner names it.</param>
    /// <returns>The result.</returns>
    public static ScanResult TooComplex(string limit) => new(ScanOutcome.TooComplex, limit);

    /// <summary>
    /// The answer about a file that was not scanned.
    /// </summary>
    /// <param name="reason">Why, in English, without anything of the file.</param>
    /// <returns>The result.</returns>
    public static ScanResult Unavailable(string reason) => new(ScanOutcome.Unavailable, reason);
}
