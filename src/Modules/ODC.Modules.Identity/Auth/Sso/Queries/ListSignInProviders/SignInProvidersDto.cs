using ODC.Modules.Identity.Auth.Sso.Dtos;

namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;

/// <summary>
/// The providers of the cabinet and what is needed to set one up.
/// </summary>
/// <param name="RedirectUri">The address to register at every provider.</param>
/// <param name="Limit">The most providers the cabinet has.</param>
/// <param name="Items">The providers by their names.</param>
public sealed record SignInProvidersDto(string RedirectUri, int Limit, IReadOnlyList<SignInProviderDto> Items);
