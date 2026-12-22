using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The PostgreSQL releases with the security fixes this release of the cabinet knows of (audit finding DB-03): the
/// oldest good minor release of every supported major one. The releases of 2026-11-12 fixed the running of foreign code
/// in the server and in <c>pg_dump</c> / <c>pg_restore</c>; 19.0 came after them (2026-11-19). An older server is no
/// reason to stop — the database would be down for a patch the operator can install while the cabinet works —, so the
/// start warns and <c>/health/ready</c> is degraded until it is updated. A major release not listed here is newer than
/// this one and will do; one older than 16 never starts (<c>DatabaseInitializer.ServerVersionRefusal</c>).
/// </summary>
public static partial class PostgresReleases
{
    /// <summary>
    /// The oldest good release of each major one.
    /// </summary>
    private static readonly Version[] Fixed = [new(16, 16), new(17, 12), new(18, 7), new(19, 0)];

    /// <summary>
    /// The oldest good release of the major release of a version.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <param name="configured">The value of <c>Database:MinimumServerVersion</c>: it raises the minimum of its own major
    /// release after a later bulletin, and never lowers it.</param>
    /// <returns>The release, or <see langword="null"/> when nothing is known of the major one.</returns>
    public static Version? MinimumOf(Version version, string? configured)
    {
        ArgumentNullException.ThrowIfNull(version);
        var known = Array.Find(Fixed, f => f.Major == version.Major);
        return Version.TryParse(configured, out var raised) && raised.Major == version.Major && (known is null || raised > known)
            ? raised
            : known;
    }

    /// <summary>
    /// What is wrong with the version of the server or of a tool.
    /// </summary>
    /// <param name="product">What it is (<c>PostgreSQL server</c>, <c>pg_dump</c>).</param>
    /// <param name="version">Its version.</param>
    /// <param name="configured">The value of <c>Database:MinimumServerVersion</c>.</param>
    /// <returns>The warning, or <see langword="null"/> when it has the fixes.</returns>
    public static string? WarningOf(string product, Version version, string? configured)
    {
        ArgumentNullException.ThrowIfNull(version);
        return MinimumOf(version, configured) is { } minimum && (version.Major, Math.Max(version.Minor, 0)).CompareTo((minimum.Major, minimum.Minor)) < 0
            ? string.Create(CultureInfo.InvariantCulture, $"The {product} is version {version.Major}.{Math.Max(version.Minor, 0)}, older than {minimum.Major}.{minimum.Minor}, the oldest release with the known security fixes: update it (docs/DEPLOYMENT.md)")
            : null;
    }

    /// <summary>
    /// Why a tool cannot work with a server: one of an older major release does not read the server's catalogs.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="version">Its version.</param>
    /// <param name="server">The server's version.</param>
    /// <returns>The reason, or <see langword="null"/> when it can.</returns>
    public static string? ToolRefusalOf(string tool, Version version, Version server)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(server);
        return version.Major < server.Major
            ? string.Create(CultureInfo.InvariantCulture, $"{tool} is of PostgreSQL {version.Major}, the server of {server.Major}: install the client tools of PostgreSQL {server.Major} and name their folder in Organizations:PostgresTools (docs/DEPLOYMENT.md).")
            : null;
    }

    /// <summary>
    /// Reads the version a tool prints (<c>pg_dump (PostgreSQL) 18.7 (Ubuntu 18.7-1.pgdg24.04+1)</c>, <c>… 19beta1</c>).
    /// </summary>
    /// <param name="output">What <c>--version</c> printed.</param>
    /// <returns>The version, or <see langword="null"/> when there is none.</returns>
    public static Version? OfTool(string? output)
        => VersionPattern().Match(output ?? string.Empty) is { Success: true } match
            ? new Version(
                int.Parse(match.Groups["major"].ValueSpan, CultureInfo.InvariantCulture),
                match.Groups["minor"].Success ? int.Parse(match.Groups["minor"].ValueSpan, CultureInfo.InvariantCulture) : 0)
            : null;

    /// <summary>
    /// The version of the PostgreSQL server now (it may be updated while the cabinet works).
    /// </summary>
    /// <param name="master">The master context.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The version the server told as the session began.</returns>
    public static async Task<Version> VersionOfAsync(MasterDbContext master, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        await master.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            return ((NpgsqlConnection)master.Database.GetDbConnection()).PostgreSqlVersion;
        }
        finally
        {
            await master.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// The version in a tool's answer.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\(PostgreSQL\) (?<major>\d{1,4})(?:\.(?<minor>\d{1,4}))?", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionPattern();
}
