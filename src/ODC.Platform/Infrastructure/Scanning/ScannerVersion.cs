using System.Globalization;

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// What the malware scanner says of itself: <c>ClamAV 1.4.1/27500/Thu Dec 24 09:26:38 2026</c> — the program, the number of
/// its signature database and when that was built. A daemon without a database gives the program alone, and one whose
/// operator turned the command off (<c>EnableVersionCommand no</c>) an error.
/// </summary>
/// <param name="Reply">The answer, as printable text for the log.</param>
/// <param name="SignaturesBuiltAt">When the signatures were built, or <see langword="null"/> when the answer does not tell.</param>
public sealed record ScannerVersion(string Reply, DateTimeOffset? SignaturesBuiltAt)
{
    /// <summary>
    /// The form of the date: that of <c>ctime</c>, which pads the day with a space.
    /// </summary>
    private const string DateFormat = "ddd MMM d HH:mm:ss yyyy";

    /// <summary>
    /// Reads an answer. The date bears no time zone (it is the daemon's own); it is taken for UTC, which moves the age by
    /// hours where days count.
    /// </summary>
    /// <param name="reply">The answer, printable.</param>
    /// <returns>The version; without a date when there is none or it is not of the known form.</returns>
    public static ScannerVersion Parse(string reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var parts = reply.Split('/', 3);
        if (parts.Length == 3 && DateTimeOffset.TryParseExact(
            parts[2],
            DateFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal,
            out var builtAt))
        {
            return new ScannerVersion(reply, builtAt);
        }

        return new ScannerVersion(reply, null);
    }
}
