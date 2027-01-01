using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Sso.Dtos;

/// <summary>
/// The settings of a sign-in provider; the body of <c>POST /api/v1/sign-in-providers</c>.
/// </summary>
/// <param name="Name">The name on the button of the sign-in page.</param>
/// <param name="Issuer">The issuer, exactly as the provider names it; of a directory its address: <c>ldaps://host</c>, or
/// <c>ldap://host</c> with StartTLS; of a SAML provider its entity ID.</param>
/// <param name="ClientId">The identifier the provider gave the cabinet; of a directory the name of the service account, of a SAML provider
/// nothing.</param>
/// <param name="ClientSecret">The secret the provider gave the cabinet, or the password of the service account; left out of a change, the former one stays (unless the
/// issuer or the client identifier changes).</param>
/// <param name="Domains">The e-mail domains the provider vouches for.</param>
/// <param name="IsEnabled">Whether people sign in with it (left out: they do).</param>
/// <param name="Kind">How it proves who a person is (left out: OpenID Connect); it never changes.</param>
/// <param name="BaseDn">The entry of a directory under which the people are looked for.</param>
/// <param name="MailAttribute">The attribute of a directory with the e-mail address (left out: <c>mail</c>).</param>
/// <param name="Saml">What a SAML provider has besides.</param>
public record SignInProviderRequestDto(
    [Display(Name = "Назва провайдера")][Required][MaxLength(IdentityProvider.NameMaxLength)] string Name,
    [Display(Name = "Адреса провайдера (issuer)")][Required][MaxLength(ProviderAddress.MaxLength)] string Issuer,
    [Display(Name = "Ідентифікатор клієнта")][MaxLength(IdentityProvider.ClientIdMaxLength)] string? ClientId,
    [Display(Name = "Секрет клієнта")][MaxLength(IdentityProvider.ClientSecretMaxLength)] string? ClientSecret,
    [Display(Name = "Домени електронної пошти")][Required][MinLength(1)][MaxLength(IdentityProvider.MaxDomains)] IReadOnlyList<string> Domains,
    bool? IsEnabled,
    IdentityProviderKind? Kind = null,
    [Display(Name = "Базовий DN")][MaxLength(DirectorySettings.BaseDnMaxLength)] string? BaseDn = null,
    DirectoryMailAttribute? MailAttribute = null,
    SamlSettingsRequestDto? Saml = null)
{
    /// <summary>
    /// Reads what a directory has besides.
    /// </summary>
    /// <returns>The settings, or <see langword="null"/> for a provider of another kind.</returns>
    internal DirectorySettings? ReadDirectory()
        => Kind == IdentityProviderKind.Directory ? new DirectorySettings(BaseDn, MailAttribute ?? DirectoryMailAttribute.Mail) : null;

    /// <summary>
    /// Reads what a SAML provider has besides.
    /// </summary>
    /// <returns>The settings, empty ones when they were left out, or <see langword="null"/> for a provider of another kind.</returns>
    internal SamlSettings? ReadSaml()
        => Kind == IdentityProviderKind.Saml ? Saml?.ToSettings() ?? new SamlSettings(null, [], null, null) : null;
}
