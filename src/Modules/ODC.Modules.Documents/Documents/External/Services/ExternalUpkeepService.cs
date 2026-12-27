using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// Every <see cref="ExternalSigningOptions.Period"/> runs <see cref="ExternalUpkeep"/> in every ready organization, each in a
/// scope of its own. It runs also while the signing without an account is turned off: what is left of it still ends.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="options">The period.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ExternalUpkeepService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IOptions<ExternalSigningOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<ExternalUpkeepService> logger) : BackgroundService
{
    /// <summary>
    /// Runs once in every ready organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many invitations ran out of time.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var total = 0;
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            var (done, expired) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<ExternalUpkeep>().RunAsync(cancellationToken),
                cancellationToken);
            if (done)
            {
                total += expired;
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
                var expired = await RunOnceAsync(stoppingToken);
                if (expired > 0)
                {
                    LogExpired(logger, expired);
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
    /// Logs how many invitations ended.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} invitations of external signers ran out of time")]
    private static partial void LogExpired(ILogger logger, int count);

    /// <summary>
    /// Logs a round that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The upkeep of the invitations of external signers failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
