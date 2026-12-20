using System.Text.RegularExpressions;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// What the registry keeps of a failed attempt of a deletion (<see cref="Organization.DeletionError"/>, review R5-V05):
/// the failure's type and message for the platform administrator's card of the organization, without the values of a
/// connection string a driver may have quoted (the log keeps the exception).
/// </summary>
internal static partial class DeletionFailure
{
    /// <summary>
    /// Describes a failure.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>The text, at most <see cref="Organization.DeletionErrorMaxLength"/> characters, on one line.</returns>
    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // Masked before it is cut: a cut inside a quoted value would leave the rest of it unmatched.
        var text = $"{exception.GetType().Name}: {exception.Message}".ReplaceLineEndings(" ").Replace("\0", string.Empty, StringComparison.Ordinal);
        text = AddressCredentials().Replace(ConnectionSecrets().Replace(text, "${name}=***"), "${scheme}***@");
        return text.Length <= Organization.DeletionErrorMaxLength ? text : text[..(Organization.DeletionErrorMaxLength - 1)] + "…";
    }

    /// <summary>
    /// The secrets of a connection string or of an SQL statement: <c>Password=…</c>, <c>PWD = '…'</c>,
    /// <c>PASSWORD 'SCRAM-SHA-256$…'</c>.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("""(?<name>\b(?:ssl\s*)?(?:password|passwd|pwd|passphrase|passfile|secret)\b)(?:\s*=\s*(?:"[^"]*"?|'[^']*'?|[^;\s]*)|\s+'[^']*'?)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ConnectionSecrets();

    /// <summary>
    /// The account in an address (<c>postgresql://user:password@host</c>).
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("""(?<scheme>\b[a-z][a-z0-9+.-]*://)[^/\s@]+@""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressCredentials();
}
