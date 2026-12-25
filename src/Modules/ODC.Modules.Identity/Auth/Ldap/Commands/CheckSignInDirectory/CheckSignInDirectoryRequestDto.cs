using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Ldap.Commands.CheckSignInDirectory;

/// <summary>
/// Body of <c>POST /api/v1/sign-in-providers/directory-check</c>.
/// </summary>
/// <param name="ProviderId">The saved directory, whose password is used when none is typed and neither the address nor the
/// service account changed.</param>
/// <param name="Address">The address: <c>ldaps://host</c>, or <c>ldap://host</c> with StartTLS.</param>
/// <param name="BindDn">The name of the service account.</param>
/// <param name="Password">Its password.</param>
/// <param name="BaseDn">The entry under which the people are looked for.</param>
/// <param name="MailAttribute">The attribute with the e-mail address (left out: <c>mail</c>).</param>
public sealed record CheckSignInDirectoryRequestDto(
    Guid? ProviderId,
    [Display(Name = "Адреса каталогу")][Required][MaxLength(ProviderAddress.MaxLength)] string Address,
    [Display(Name = "Службовий обліковий запис")][Required][MaxLength(IdentityProvider.ClientIdMaxLength)] string BindDn,
    [Display(Name = "Пароль службового облікового запису")][MaxLength(IdentityProvider.ClientSecretMaxLength)] string? Password,
    [Display(Name = "Базовий DN")][Required][MaxLength(DirectorySettings.BaseDnMaxLength)] string BaseDn,
    DirectoryMailAttribute? MailAttribute = null);
