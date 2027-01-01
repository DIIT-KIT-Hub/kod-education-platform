using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Dtos;

namespace ODC.Modules.Identity.Auth.Sso.Commands.UpdateSignInProvider;

/// <summary>
/// Body of <c>PUT /api/v1/sign-in-providers/{id}</c>.
/// </summary>
/// <param name="Name">The name on the button of the sign-in page.</param>
/// <param name="Issuer">The issuer, exactly as the provider names it; of a directory its address, of a SAML provider its entity ID.</param>
/// <param name="ClientId">The identifier the provider gave the cabinet; of a directory the name of the service account, of a SAML provider
/// nothing.</param>
/// <param name="ClientSecret">A new secret or password; left out, the former one stays (unless the issuer or the client identifier
/// changes).</param>
/// <param name="Domains">The e-mail domains the provider vouches for.</param>
/// <param name="IsEnabled">Whether people sign in with it (left out: they do).</param>
/// <param name="Revision">The revision of the provider the change was made from.</param>
/// <param name="Kind">How it proves who a person is (left out: OpenID Connect); it never changes.</param>
/// <param name="BaseDn">The entry of a directory under which the people are looked for.</param>
/// <param name="MailAttribute">The attribute of a directory with the e-mail address (left out: <c>mail</c>).</param>
/// <param name="Saml">What a SAML provider has besides.</param>
public sealed record UpdateSignInProviderRequestDto(
    string Name,
    string Issuer,
    string? ClientId,
    string? ClientSecret,
    IReadOnlyList<string> Domains,
    bool? IsEnabled,
    [Display(Name = "Версія запису")][Required] string? Revision,
    IdentityProviderKind? Kind = null,
    string? BaseDn = null,
    DirectoryMailAttribute? MailAttribute = null,
    SamlSettingsRequestDto? Saml = null) : SignInProviderRequestDto(Name, Issuer, ClientId, ClientSecret, Domains, IsEnabled, Kind, BaseDn, MailAttribute, Saml);
