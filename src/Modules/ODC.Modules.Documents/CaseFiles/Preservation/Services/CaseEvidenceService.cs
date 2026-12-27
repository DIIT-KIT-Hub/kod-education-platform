using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// Stamps the closed cases of every ready organization and renews their evidence records, a batch each
/// <see cref="PreservationOptions.Period"/> (<see cref="EvidenceStamper"/>); nothing while
/// <see cref="PreservationOptions.Enabled"/> is off.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="alerts">The late renewals the readiness tells of.</param>
/// <param name="integrity">The damaged files it tells of, found here as well as by the regular check.</param>
/// <param name="options">The settings.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class CaseEvidenceService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    EvidenceAlerts alerts,
    IntegrityAlerts integrity,
    IOptions<PreservationOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<CaseEvidenceService> logger) : BackgroundService
{
    /// <summary>
    /// Stamps a batch of every ready organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the round is done.</returns>
    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var organizations = await registry.GetAllAsync(cancellationToken);
        var ids = organizations.Select(static o => o.Id).ToHashSet();
        alerts.Keep(ids);
        integrity.Keep(ids);
        foreach (var organization in organizations)
        {
            var (isDone, open) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<EvidenceStamper>().RunAsync(cancellationToken), cancellationToken);
            if (isDone)
            {
                alerts.SetChecked(organization.Id, open.Overdue);
                integrity.Set(organization.Id, open.Damaged);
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
    [LoggerMessage(Level = LogLevel.Warning, Message = "Stamping the closed cases failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
