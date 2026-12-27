using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Substitution.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// Every <see cref="SubstitutionOptions.Period"/> runs <see cref="RouteUpkeep"/> in every ready organization, each in a
/// scope of its own: one that is behind or fails is logged and left for the next round.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="options">The period.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RouteUpkeepService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IOptions<SubstitutionOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<RouteUpkeepService> logger) : BackgroundService
{
    /// <summary>
    /// Runs once in every ready organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many absences and documents changed.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var total = 0;
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            var (done, changed) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<RouteUpkeep>().RunAsync(cancellationToken),
                cancellationToken);
            if (done)
            {
                total += changed;
            }
        }

        return total;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Period, time);
        do
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                var changed = await RunOnceAsync(stoppingToken);
                if (changed > 0)
                {
                    LogChanged(logger, changed);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs how much changed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Handed over the tasks of {Count} absences and unfilled steps of routes")]
    private static partial void LogChanged(ILogger logger, int count);

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Handing over the tasks of absent people failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
