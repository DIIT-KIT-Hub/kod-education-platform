using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// Checks the stored files of filed documents in every ready organization, a batch each <see cref="LongTermOptions.Period"/>
/// (<see cref="DocumentIntegrity"/>); nothing while <see cref="LongTermOptions.Enabled"/> is off.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="alerts">What the readiness tells.</param>
/// <param name="options">The settings.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class CaseFileIntegrityService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IntegrityAlerts alerts,
    IOptions<LongTermOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<CaseFileIntegrityService> logger) : BackgroundService
{
    /// <summary>
    /// Checks a batch of every ready organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the round is done.</returns>
    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var organizations = await registry.GetAllAsync(cancellationToken);
        alerts.Keep(organizations.Select(static o => o.Id).ToHashSet());
        foreach (var organization in organizations)
        {
            var (isDone, open) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<DocumentIntegrity>().RunAsync(cancellationToken), cancellationToken);
            if (isDone)
            {
                alerts.SetChecked(organization.Id, open);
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
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Checking the stored files of documents failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
