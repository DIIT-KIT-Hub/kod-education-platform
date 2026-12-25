namespace ODC.Modules.Identity.Auth.Ldap.Domain;

/// <summary>
/// The attribute of a directory's entry that holds the person's e-mail address. A closed list: a free name could point at an
/// attribute people change themselves.
/// </summary>
public enum DirectoryMailAttribute
{
    /// <summary><c>mail</c>.</summary>
    Mail = 0,

    /// <summary><c>userPrincipalName</c> of Active Directory.</summary>
    UserPrincipalName = 1,
}
