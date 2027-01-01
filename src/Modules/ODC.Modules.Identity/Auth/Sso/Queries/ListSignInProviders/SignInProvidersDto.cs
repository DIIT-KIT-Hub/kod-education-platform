using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Sso.Dtos;

namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;

/// <summary>
/// The providers of the cabinet and what is needed to set one up.
/// </summary>
/// <param name="RedirectUri">The address to register at every provider of OpenID Connect.</param>
/// <param name="Limit">The most providers the cabinet has.</param>
/// <param name="Items">The providers by their names.</param>
/// <param name="DirectoryHosts">The directories the operator lets the server connect to; without any, directories are off.</param>
/// <param name="Saml">What every provider of SAML 2.0 is told of the cabinet.</param>
public sealed record SignInProvidersDto(string RedirectUri, int Limit, IReadOnlyList<SignInProviderDto> Items, IReadOnlyList<string> DirectoryHosts, SamlServiceDto Saml);
