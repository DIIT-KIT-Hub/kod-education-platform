using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// The addresses of the cabinet as a service provider of SAML 2.0, all from its public address and never from a request.
/// </summary>
internal static class SamlAddresses
{
    /// <summary>
    /// Names the cabinet to the providers. The entity ID is the address of the metadata, as SAML 2.0 Metadata §4.1 suggests.
    /// </summary>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The entity ID and the addresses.</returns>
    public static SamlServiceDto Of(string siteUrl)
    {
        var root = $"{siteUrl.TrimEnd('/')}{ApiRoutes.Root}/auth/sso/saml";
        return new SamlServiceDto($"{root}/metadata", $"{root}/acs", $"{root}/metadata");
    }
}
