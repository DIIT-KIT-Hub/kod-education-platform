using System.Reflection;

namespace ODC.Platform.Modules;

/// <summary>
/// The modules the host composed (set once at startup by <c>AddApplication</c>, and by the tests' module initializer):
/// the platform finds their entities, handlers, controllers, integration events and translations through it without
/// referencing any module.
/// </summary>
public static class ModuleCatalog
{
    /// <summary>
    /// Guards <see cref="Use"/>.
    /// </summary>
    private static readonly Lock Gate = new();

    /// <summary>
    /// The modules, once set.
    /// </summary>
    private static IReadOnlyList<IModule>? _modules;

    /// <summary>
    /// Gets the modules.
    /// </summary>
    public static IReadOnlyList<IModule> All => _modules
        ?? throw new InvalidOperationException("ModuleCatalog.Use was not called: the platform does not know the modules (the host calls it in Program, before AddApplication; the tests in their module initializer).");

    /// <summary>
    /// Gets the platform's assembly and those of the modules.
    /// </summary>
    public static IReadOnlyList<Assembly> Assemblies => field ??= [.. All.Select(static m => m.GetType().Assembly).Prepend(typeof(ModuleCatalog).Assembly).Distinct()];

    /// <summary>
    /// Gets the assemblies of <see cref="Assemblies"/> and every cabinet assembly they reference (the modules' contracts,
    /// the shared kernel).
    /// </summary>
    public static IReadOnlyList<Assembly> WithContracts => field ??=
    [
        .. Assemblies
            .SelectMany(static a => a.GetReferencedAssemblies()
                .Where(static name => name.Name?.StartsWith("ODC.", StringComparison.Ordinal) == true)
                .Select(Assembly.Load)
                .Prepend(a))
            .Distinct(),
    ];

    /// <summary>
    /// Sets the modules (again with the same list is allowed: the tests and the host may both call it).
    /// </summary>
    /// <param name="modules">The modules, in the order of their dependencies.</param>
    public static void Use(IReadOnlyList<IModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        lock (Gate)
        {
            if (_modules is { } current)
            {
                if (!current.Select(static m => m.GetType()).SequenceEqual(modules.Select(static m => m.GetType())))
                {
                    throw new InvalidOperationException("ModuleCatalog already holds another list of modules.");
                }

                return;
            }

            _modules = modules;
        }
    }
}
