using ODC.Modules.Organizations.Organizations.Endpoints;
using ODC.Platform.Modules;

namespace ODC.Modules.Organizations;

/// <summary>
/// The organizations of the platform: the registry as the platform administrator sees it (list, card, suspension,
/// resumption, deletion, password rotation).
/// </summary>
public sealed class OrganizationsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Organizations";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
        => endpoints.MapOrganizations();
}
