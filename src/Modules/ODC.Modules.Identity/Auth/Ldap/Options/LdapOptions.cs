using System.ComponentModel.DataAnnotations;
using ODC.Platform.Infrastructure.Identity.Guards;

namespace ODC.Modules.Identity.Auth.Ldap.Options;

/// <summary>
/// The sign-in with the password of an organization's directory (section <c>Authentication:Ldap</c>). The operator alone
/// decides where the server connects: a directory lives on a private address, so the rule of public addresses cannot guard
/// it. Without a host the feature is off.
/// </summary>
public sealed class LdapOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Authentication:Ldap";

    /// <summary>
    /// Gets or sets the exact DNS names of the directories the server may connect to.
    /// </summary>
    public List<string> AllowedHosts { get; set; } = [];

    /// <summary>
    /// Gets or sets the PEM files with the certificates of the authorities that issue the directories' certificates (an
    /// organization's own CA). With any, only these are trusted for the directories; without, the system's trust.
    /// </summary>
    public List<string> TrustedCertificates { get; set; } = [];

    /// <summary>
    /// Gets or sets how long one conversation with a directory may take: the connection, TLS, the bind and the search.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:00:30")]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets how many passwords the directories check at once for one server of the cabinet; a quarter more is kept for
    /// the known devices.
    /// </summary>
    [Range(1, 256)]
    public int MaxConcurrentChecks { get; set; } = 16;

    /// <summary>
    /// Gets or sets the shortest time a refused attempt takes, so what was asked of the directory cannot be told by it.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:00:10")]
    public TimeSpan MinimumRequestDuration { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets the wrong passwords of one address from unknown devices, from everywhere, that lock it for such devices.
    /// It must stay below the lockout threshold of the directory: else strangers lock its people out through the cabinet.
    /// </summary>
    [Range(2, 1000)]
    public int AccountLockThreshold { get; set; } = 4;

    /// <summary>
    /// Gets or sets the window of these wrong passwords.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "7.00:00:00")]
    public TimeSpan AccountWindow { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Gets or sets how long the address refuses unknown devices then; one try passes per lock.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "7.00:00:00")]
    public TimeSpan AccountLockout { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Gets the limits of an address.
    /// </summary>
    internal SignInGuardLimits AddressLimits => new(AccountLockThreshold, AccountWindow, AccountLockout);

    /// <summary>
    /// Whether the server may connect to a host.
    /// </summary>
    /// <param name="host">The DNS name.</param>
    /// <returns>The result.</returns>
    public bool IsAllowedHost(string host) => AllowedHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
}
