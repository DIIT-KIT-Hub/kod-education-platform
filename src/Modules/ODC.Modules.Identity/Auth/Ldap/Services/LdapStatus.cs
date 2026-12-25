namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// How a conversation with a directory ended.
/// </summary>
internal enum LdapStatus
{
    /// <summary>The directory did what was asked.</summary>
    Done = 0,

    /// <summary>The directory answered and refused the name or the password.</summary>
    Refused = 1,

    /// <summary>The service account may sign in, but the base entry does not exist or may not be read.</summary>
    NoBase = 2,

    /// <summary>The directory did not answer, or its certificate or its answers cannot be trusted.</summary>
    Unavailable = 3,
}
