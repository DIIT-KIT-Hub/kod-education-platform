namespace ODC.Platform.Modules;

/// <summary>
/// Registers the background services of the cabinet, each with the place it runs in and with what it does during a
/// maintenance (a service that pauses awaits <c>MaintenancePause.WaitAsync</c> before each round; ADR 0011). <c>AddHostedService</c> itself is
/// banned (<c>src/BannedSymbols.txt</c>): a service without a place would run twice once the cabinet is split.
/// </summary>
public static class BackgroundWork
{
    /// <summary>
    /// Registers a hosted service that runs only in the processes of a place. One registered as a service of its own before
    /// (to be called by others too) runs as that very instance.
    /// </summary>
    /// <typeparam name="TService">The background service.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="place">Where it runs.</param>
    /// <param name="maintenance">Whether it goes on or waits while the cabinet is read-only or closed.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddBackgroundWork<TService>(this IServiceCollection services, WorkPlace place, DuringMaintenance maintenance)
        where TService : class, IHostedService
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton(new BackgroundWorkPlacement(typeof(TService), place, maintenance));
        if (!IsHere(place, services.FindProcessRole()))
        {
            return services;
        }

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): the one place that registers hosted services, after their place was decided.
        return services.Any(static d => d.ServiceType == typeof(TService))
            ? services.AddHostedService(static provider => provider.GetRequiredService<TService>())
            : services.AddHostedService<TService>();
#pragma warning restore RS0030
    }

    /// <summary>
    /// Whether the services of a place run in a process.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="role">What the process does.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is no place.</exception>
    private static bool IsHere(WorkPlace place, IProcessRole role) => place switch
    {
        WorkPlace.Worker => role.RunsBackgroundWork,
        WorkPlace.Web => role.ServesRequests,
        WorkPlace.Auth => role.IssuesTokens,
        WorkPlace.Every => true,
        _ => throw new ArgumentOutOfRangeException(nameof(place), place, "Not a place of background work."),
    };
}
