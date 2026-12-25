using Microsoft.Extensions.Options;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Integrations.Scim.Connections.Services;

/// <summary>
/// The address of SCIM in the organization of the unit of work, by the cabinet's own address and never by a header.
/// </summary>
/// <param name="organization">The organization.</param>
/// <param name="email">The cabinet's address.</param>
internal sealed class ScimAddress(OrganizationContext organization, IOptions<EmailOptions> email)
{
    /// <summary>
    /// The path of the protocol under the address of an organization.
    /// </summary>
    public const string Path = $"{ApiRoutes.Root}/scim/v2";

    /// <summary>
    /// Builds the base address an identity system is given.
    /// </summary>
    /// <returns>The address without a slash at its end.</returns>
    public string Build()
        => $"{email.Value.SiteUrl.TrimEnd('/')}{OrganizationPathMiddleware.Prefix}/{Uri.EscapeDataString(organization.Require().Code)}/{Path.TrimStart('/')}";
}
