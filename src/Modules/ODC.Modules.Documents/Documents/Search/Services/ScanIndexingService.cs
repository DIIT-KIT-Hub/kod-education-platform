using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Has the scans of every ready organization read (<see cref="ScanIndexer"/>), when that is turned on: every
/// <see cref="SearchOptions.Period"/>, one scan of each organization in turn, so a mass import of one never holds up the
/// others. It is apart from <see cref="DocumentIndexingService"/>: a scan takes minutes, a text a moment.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="recognizer">Reads the scans.</param>
/// <param name="search">The period.</param>
/// <param name="options">Whether it is on, and how many scans are read at once.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ScanIndexingService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    ITextRecognizer recognizer,
    IOptions<SearchOptions> search,
    IOptions<RecognitionOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<ScanIndexingService> logger) : BackgroundService
{
    /// <summary>
    /// Reads scans until none waits, the files of the day are used up or the service gives no answer.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many scans were dealt with.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var total = 0;
        var waiting = new ConcurrentBag<Organization>(await registry.GetAllAsync(cancellationToken));

        // A service that is down is asked first, so it costs no scan an attempt.
        while (!waiting.IsEmpty && await recognizer.IsReadyAsync(cancellationToken))
        {
            var more = new ConcurrentBag<Organization>();
            await Parallel.ForEachAsync(
                waiting,
                new ParallelOptions { MaxDegreeOfParallelism = options.Value.Concurrency, CancellationToken = cancellationToken },
                async (organization, ct) =>
                {
                    if (await scopes.TryRunAsync(organization, services => services.GetRequiredService<ScanIndexer>().RunAsync(ct), ct) is (true, true))
                    {
                        more.Add(organization);
                    }
                });
            total += more.Count;
            waiting = more;
        }

        return total;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                if (await RunOnceAsync(stoppingToken) is > 0 and var count)
                {
                    LogRead(count);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(exception);
            }

            await Task.Delay(search.Value.Period, time, stoppingToken);
        }
    }

    /// <summary>
    /// Logs the number of scans.
    /// </summary>
    /// <param name="count">The number.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Dealt with {Count} scans of documents for the search")]
    private partial void LogRead(int count);

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Recognizing the words of scans failed; the next round tries again")]
    private partial void LogFailed(Exception exception);
}
