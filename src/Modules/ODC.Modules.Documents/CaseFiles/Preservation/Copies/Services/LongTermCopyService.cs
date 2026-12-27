using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Makes and renews the long-term copies of every ready organization at the start and in every period
/// (<see cref="LongTermCopyOptions"/>; off by default).
/// </summary>
/// <param name="registry">The organizations.</param>
/// <param name="scopes">Work in their databases.</param>
/// <param name="alerts">Keeps what is damaged or late for the readiness.</param>
/// <param name="options">The settings.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class LongTermCopyService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    LongTermCopyAlerts alerts,
    IOptions<LongTermCopyOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<LongTermCopyService> logger) : BackgroundService
{
    /// <summary>
    /// Works on a batch of every organization. One that is not ready or fails keeps what was known of it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every organization had its turn.</returns>
    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var organizations = await registry.GetAllAsync(cancellationToken);
        alerts.Keep(organizations.Select(static o => o.Id).ToHashSet());
        foreach (var organization in organizations)
        {
            var (isDone, troubled) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<LongTermCopyStamper>().RunAsync(cancellationToken), cancellationToken);
            if (isDone)
            {
                alerts.SetChecked(organization.Id, troubled);
            }
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.Period, time);
        do
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs a round that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The work on the long-term copies failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
