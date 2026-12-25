namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// The outcome of a search.
/// </summary>
/// <param name="Status">How it ended.</param>
/// <param name="Entries">The people found: two at most, since only one is ever accepted.</param>
internal sealed record LdapSearch(LdapStatus Status, IReadOnlyList<LdapEntry> Entries);
