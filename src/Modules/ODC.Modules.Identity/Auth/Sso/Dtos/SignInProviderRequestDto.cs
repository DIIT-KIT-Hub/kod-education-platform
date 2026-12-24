using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Sso.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/sign-in-providers</c> and <c>PUT /api/v1/sign-in-providers/{id}</c>.
/// </summary>
/// <param name="Name">The name on the button of the sign-in page.</param>
/// <param name="Issuer">The issuer, exactly as the provider names it.</param>
/// <param name="ClientId">The identifier the provider gave the cabinet.</param>
/// <param name="ClientSecret">The secret the provider gave the cabinet; left out of a change, the former one stays (unless the
/// issuer or the client identifier changes).</param>
/// <param name="Domains">The e-mail domains the provider vouches for.</param>
/// <param name="IsEnabled">Whether people sign in with it (left out: they do).</param>
public sealed record SignInProviderRequestDto(
    [Display(Name = "Назва провайдера")][Required][MaxLength(IdentityProvider.NameMaxLength)] string Name,
    [Display(Name = "Адреса провайдера (issuer)")][Required][MaxLength(ProviderAddress.MaxLength)] string Issuer,
    [Display(Name = "Ідентифікатор клієнта")][Required][MaxLength(IdentityProvider.ClientIdMaxLength)] string ClientId,
    [Display(Name = "Секрет клієнта")][MaxLength(IdentityProvider.ClientSecretMaxLength)] string? ClientSecret,
    [Display(Name = "Домени електронної пошти")][Required][MinLength(1)][MaxLength(IdentityProvider.MaxDomains)] IReadOnlyList<string> Domains,
    bool? IsEnabled);
