using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Sso.Dtos;

/// <summary>
/// A provider as the platform's administrator sees it; its secret is never shown.
/// </summary>
/// <param name="Id">The provider.</param>
/// <param name="Name">The name on the button of the sign-in page.</param>
/// <param name="Issuer">The issuer; of a directory its address (<c>ldaps://</c>, or <c>ldap://</c> with StartTLS), of a
/// SAML provider its entity ID.</param>
/// <param name="ClientId">The identifier the provider gave the cabinet; of a directory its service account; empty of a SAML
/// provider.</param>
/// <param name="Domains">The e-mail domains, in the alphabetical order.</param>
/// <param name="IsEnabled">Whether people sign in with it.</param>
/// <param name="LinkedAccounts">How many accounts are linked with it.</param>
/// <param name="CreatedAt">When it was set up.</param>
/// <param name="Kind">How it proves who a person is.</param>
/// <param name="BaseDn">The entry of a directory under which the people are looked for.</param>
/// <param name="MailAttribute">The attribute of a directory with the e-mail address.</param>
/// <param name="Saml">What a SAML provider has besides.</param>
/// <param name="Revision">The revision a change of the provider names.</param>
public sealed record SignInProviderDto(
    Guid Id,
    string Name,
    string Issuer,
    string ClientId,
    IReadOnlyList<string> Domains,
    bool IsEnabled,
    int LinkedAccounts,
    DateTimeOffset CreatedAt,
    IdentityProviderKind Kind,
    string? BaseDn,
    DirectoryMailAttribute? MailAttribute,
    SamlSettingsDto? Saml,
    string Revision);
