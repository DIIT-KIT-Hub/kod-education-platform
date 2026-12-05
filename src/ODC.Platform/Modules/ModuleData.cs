using Microsoft.EntityFrameworkCore;

namespace ODC.Platform.Modules;

/// <summary>
/// The entities of a module in each database and its model conventions (enums stored as names). The database contexts
/// map the platform's entities and those of every module (<see cref="ModuleCatalog"/>); a module reads its sets through
/// extension properties of the contexts that only it can see.
/// </summary>
/// <param name="master">The module's entities in the master database.</param>
/// <param name="organization">The module's entities in every organization's database.</param>
/// <param name="conventions">The module's conventions (e.g. its enums as strings), or <see langword="null"/>.</param>
public sealed class ModuleData(IReadOnlyCollection<Type> master, IReadOnlyCollection<Type> organization, Action<ModelConfigurationBuilder>? conventions = null)
{
    /// <summary>
    /// Gets the data of a module without entities.
    /// </summary>
    public static ModuleData None { get; } = new([], []);

    /// <summary>
    /// Gets the module's entities in the master database.
    /// </summary>
    public IReadOnlyCollection<Type> Master { get; } = master;

    /// <summary>
    /// Gets the module's entities in every organization's database.
    /// </summary>
    public IReadOnlyCollection<Type> Organization { get; } = organization;

    /// <summary>
    /// Gets the module's model conventions, if any.
    /// </summary>
    public Action<ModelConfigurationBuilder>? Conventions { get; } = conventions;
}
