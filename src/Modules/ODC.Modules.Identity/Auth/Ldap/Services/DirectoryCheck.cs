namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// What a directory said about a typed password.
/// </summary>
/// <param name="Status"><see cref="LdapStatus.Done"/> for the right password of the very account,
/// <see cref="LdapStatus.Refused"/> for anything else it answered, <see cref="LdapStatus.Unavailable"/> when it did not.</param>
/// <param name="Subject">The person's identifier, with the right password alone.</param>
/// <param name="Reason">Why it was refused, for the audit trail alone.</param>
/// <param name="ReachedBind">Whether a password — the typed one or a random one in its place — was sent for a person: such an
/// attempt stays counted, whatever became of the answer.</param>
internal sealed record DirectoryCheck(LdapStatus Status, string? Subject, string Reason, bool ReachedBind);
