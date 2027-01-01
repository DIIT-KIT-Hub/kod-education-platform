namespace ODC.Modules.Identity.Auth.Sso.Domain;

/// <summary>
/// How a provider proves who a person is.
/// </summary>
public enum IdentityProviderKind
{
    /// <summary>With an OpenID Connect token, on the provider's own page.</summary>
    OpenIdConnect = 0,

    /// <summary>With the password of a directory (LDAP, Active Directory), typed on the cabinet's page.</summary>
    Directory = 1,

    /// <summary>With a signed SAML 2.0 assertion, on the provider's own page.</summary>
    Saml = 2,
}
