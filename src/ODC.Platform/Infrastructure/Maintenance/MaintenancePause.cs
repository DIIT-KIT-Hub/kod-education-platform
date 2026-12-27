using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// Holds the routine background work while the cabinet is read-only or closed (ADR 0011): a service registered with
/// <see cref="Modules.DuringMaintenance.Pauses"/> awaits <see cref="WaitAsync"/> before each of its rounds. After the
/// maintenance every service goes on after a random pause of its own, so the work that waited does not begin all at once.
/// </summary>
/// <param name="state">The maintenance as this process knows it.</param>
/// <param name="options">The settings.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class MaintenancePause(MaintenanceState state, IOptions<MaintenanceOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// How often a waiting service looks whether the maintenance is over.
    /// </summary>
    private static readonly TimeSpan Look = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets a value indicating whether the routine work waits now.
    /// </summary>
    public bool IsOn => state.PausesRoutineWork;

    /// <summary>
    /// Returns at once while the cabinet works; during a maintenance, once it is over and this service's pause passed.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        if (!state.PausesRoutineWork)
        {
            return;
        }

        while (state.PausesRoutineWork)
        {
            await Task.Delay(Look, timeProvider, cancellationToken);
        }

        var spread = options.Value.ResumeSpreadSeconds;
        if (spread > 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(0, spread * 1000)), timeProvider, cancellationToken);
        }
    }
}
