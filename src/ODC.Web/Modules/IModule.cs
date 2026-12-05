namespace ODC.Web.Modules;

/// <summary>
/// A module of the cabinet: a business capability with its own slices, entities and rules. Other modules reach it only
/// through its contracts (<c>ODC.Web.Modules.&lt;Name&gt;.Contracts</c>); its slices, handlers, endpoints and EF Core
/// configurations are found by scanning the assembly.
/// </summary>
public interface IModule
{
    /// <summary>
    /// Gets the name of the module (the folder and namespace below <c>ODC.Web.Modules</c>).
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Adds the module's own services (desks, rules, reactions that are not request handlers).
    /// </summary>
    /// <param name="services">The service collection.</param>
    void AddServices(IServiceCollection services);
}
