namespace ODC.Platform.Modules;

/// <summary>
/// The demo data of a module, seeded at a start once the platform migrated and seeded its own data (registered by the
/// module as a scoped service). Each module's step runs on its own: a failure is logged and the next start tries again.
/// </summary>
public interface IModuleSeed
{
    /// <summary>
    /// Seeds the module's demo data (only with <c>Seed:DemoData</c>; must do nothing when it is there already).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task SeedDemoAsync(CancellationToken cancellationToken);
}
