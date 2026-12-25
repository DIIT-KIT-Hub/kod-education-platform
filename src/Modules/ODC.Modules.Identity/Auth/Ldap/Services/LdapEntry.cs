namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// A person a directory found.
/// </summary>
/// <param name="Dn">The name the person's bind takes; never shown to anybody.</param>
/// <param name="Subject">The identifier that never changes nor goes to another person (<see cref="LdapSubject"/>), or
/// <see langword="null"/> when the directory gives none.</param>
/// <param name="Addresses">The e-mail addresses.</param>
internal sealed record LdapEntry(string Dn, string? Subject, IReadOnlyList<string> Addresses);
