using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ODC.Platform.Modules;

/// <summary>
/// Reads the role of the process and keeps it among the services. It is registered before everything else, since what the
/// platform, the modules and the host register depends on it.
/// </summary>
public static class ProcessRoles
{
    /// <summary>
    /// The setting that names the role.
    /// </summary>
    public const string SettingKey = "Hosting:Role";

    /// <summary>
    /// Reads the role; without the setting one process does everything.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The role.</returns>
    /// <exception cref="InvalidOperationException">The setting names no role.</exception>
    public static ProcessRole Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var value = configuration[SettingKey]?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return ProcessRole.All;
        }

        // By the name alone: Enum.TryParse would take a number too.
        foreach (var role in Enum.GetValues<ProcessRole>())
        {
            if (string.Equals(role.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                return role;
            }
        }

        throw new InvalidOperationException($"{SettingKey} is \"{value}\": it must be All (one process does everything), Web, Auth or Worker.");
    }

    /// <summary>
    /// Registers the role of this process.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="role">The role.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddProcessRole(this IServiceCollection services, ProcessRole role)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IProcessRole>(new CurrentProcessRole(role));
        return services;
    }

    /// <summary>
    /// Finds the role while the services are being registered.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The registered role; everything in one process when none is registered.</returns>
    public static IProcessRole FindProcessRole(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.Select(static d => d is { IsKeyedService: false, ImplementationInstance: IProcessRole role } ? role : null).FirstOrDefault(static r => r is not null)
            ?? new CurrentProcessRole(ProcessRole.All);
    }
}
