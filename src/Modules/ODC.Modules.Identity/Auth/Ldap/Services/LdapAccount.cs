namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// The name and the password a connection signs in with. No record: its text would hold the password.
/// </summary>
/// <param name="name">The name (a DN).</param>
/// <param name="password">The password.</param>
internal sealed class LdapAccount(string name, string password)
{
    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the password.
    /// </summary>
    public string Password { get; } = password;
}
