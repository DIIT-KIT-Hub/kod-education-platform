using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Saml.Dtos;

/// <summary>
/// What is set up for a SAML 2.0 provider besides its entity ID, its name and its domains.
/// </summary>
/// <param name="SsoUrl">The address the browser takes the request to (the HTTP-Redirect binding).</param>
/// <param name="Certificates">The certificates whose keys may sign the provider's answers, as base64 or PEM.</param>
/// <param name="SubjectAttribute">The attribute with the identifier of a person that never changes (left out: the persistent
/// <c>NameID</c>).</param>
/// <param name="EmailAttribute">The attribute with the e-mail address (left out: the <c>NameID</c> of the format
/// <c>emailAddress</c>).</param>
public sealed record SamlSettingsRequestDto(
    [Display(Name = "Адреса входу (SSO URL)")][Required][MaxLength(ProviderAddress.MaxLength)] string SsoUrl,
    [Display(Name = "Сертифікати підпису")][Required][MinLength(1)][MaxLength(SamlSettings.MaxCertificates)] IReadOnlyList<string> Certificates,
    [Display(Name = "Атрибут незмінного ідентифікатора")][MaxLength(SamlSettings.AttributeMaxLength)] string? SubjectAttribute,
    [Display(Name = "Атрибут електронної пошти")][MaxLength(SamlSettings.AttributeMaxLength)] string? EmailAttribute)
{
    /// <summary>
    /// Reads the settings.
    /// </summary>
    /// <returns>The settings.</returns>
    internal SamlSettings ToSettings() => new(SsoUrl, Certificates, SubjectAttribute, EmailAttribute);
}
