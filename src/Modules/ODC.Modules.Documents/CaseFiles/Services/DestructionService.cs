using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// Carries out the acts of destruction whose execution somebody confirmed (<see cref="DocumentDestruction"/>): at once in the
/// organization it was confirmed in, and every <see cref="CaseFileOptions.ExecutionPeriod"/> in every ready organization, so
/// an execution cut off by a crash goes on from where it stopped. It begins no act by itself.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="signal">The organizations whose act was just begun.</param>
/// <param name="options">The period.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DestructionService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    DestructionSignal signal,
    IOptions<CaseFileOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<DestructionService> logger) : BackgroundService
{
    /// <summary>
    /// Carries out the acts under way.
    /// </summary>
    /// <param name="only">The organizations to work on, or <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many documents were destroyed.</returns>
    internal async Task<int> RunOnceAsync(IReadOnlySet<Guid>? only, CancellationToken cancellationToken)
    {
        var total = 0;
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            if (only is null || only.Contains(organization.Id))
            {
                var (_, destroyed) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<DocumentDestruction>().RunAsync(cancellationToken), cancellationToken);
                total += destroyed;
            }
        }

        return total;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        IReadOnlySet<Guid>? only = null;
        var nextRound = time.GetUtcNow();
        while (!stoppingToken.IsCancellationRequested)
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                if (time.GetUtcNow() >= nextRound)
                {
                    only = null;
                    nextRound = time.GetUtcNow() + options.Value.ExecutionPeriod;
                }

                if (only is not { Count: 0 })
                {
                    _ = await RunOnceAsync(only, stoppingToken);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }

            var wait = nextRound - time.GetUtcNow();
            only = await signal.WaitAsync(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, stoppingToken);
        }
    }

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Carrying out the acts of destruction failed; the next round goes on")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
