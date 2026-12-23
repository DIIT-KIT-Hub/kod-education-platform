namespace ODC.Platform.Modules;

/// <summary>
/// A module of the cabinet: a business capability with its own slices, entities and rules. Other modules reach it only
/// through its contracts (<c>ODC.Modules.&lt;Name&gt;.Contracts</c>); its handlers and EF Core configurations are
/// found by scanning its assembly, its addresses are the ones it maps. The platform knows the modules only through this
/// interface and <see cref="ModuleCatalog"/>.
/// </summary>
public interface IModule
{
    /// <summary>
    /// Gets the name of the module (its assembly and namespace are <c>ODC.Modules.&lt;Name&gt;</c>).
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the module's entities in each database (the contexts map them with the configurations of its assembly).
    /// </summary>
    ModuleData Data => ModuleData.None;

    /// <summary>
    /// Adds the module's own services (shared logic, options and their validation, background services, reactions that are not request
    /// handlers).
    /// </summary>
    /// <param name="services">The service collection.</param>
    void AddServices(IServiceCollection services);

    /// <summary>
    /// Maps the module's addresses: a group per resource (<c>&lt;Feature&gt;/Endpoints</c>), which lists the endpoints of its
    /// slices.
    /// </summary>
    /// <param name="endpoints">
    /// The secure root of the site: signed-in people only, the antiforgery token and the checks of every request
    /// (<see cref="Endpoints.ApiEndpoints"/>).
    /// </param>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
