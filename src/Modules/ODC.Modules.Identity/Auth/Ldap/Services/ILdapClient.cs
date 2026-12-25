using ODC.Modules.Identity.Auth.Ldap.Domain;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// Talks to a directory. Neither method throws because of the directory, and neither keeps or logs a password.
/// </summary>
internal interface ILdapClient
{
    /// <summary>
    /// Signs in as the service account and searches.
    /// </summary>
    /// <param name="server">The directory.</param>
    /// <param name="account">The service account.</param>
    /// <param name="query">The search.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people found, or how it failed.</returns>
    Task<LdapSearch> FindAsync(LdapServer server, LdapAccount account, LdapQuery query, CancellationToken cancellationToken);

    /// <summary>
    /// Checks a person's password on a connection of its own.
    /// </summary>
    /// <param name="server">The directory.</param>
    /// <param name="account">The person's entry and the typed password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see cref="LdapStatus.Done"/> for the right password.</returns>
    Task<LdapStatus> BindAsync(LdapServer server, LdapAccount account, CancellationToken cancellationToken);
}
