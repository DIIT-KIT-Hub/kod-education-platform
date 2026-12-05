using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Modules;

/// <summary>
/// What a module does at every start once the platform migrated and seeded its own data (registered by the module as a
/// scoped service). Each step runs on its own: a failure is logged and the next start tries again.
/// </summary>
public interface IModuleSeed
{
    /// <summary>
    /// Seeds the module's demo data (only with <c>Seed:DemoData</c>; must do nothing when it is there already).
    /// </summary>
    /// <param name="root">The first organization.</param>
    /// <param name="fund">The second demo organization, if it was created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task SeedDemoAsync(Organization root, Organization? fund, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Brings what the module keeps outside the organizations' databases in line with them (every start).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
