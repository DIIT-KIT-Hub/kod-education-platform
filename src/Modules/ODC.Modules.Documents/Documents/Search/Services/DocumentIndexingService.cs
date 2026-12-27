using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Keeps the texts of the documents indexed (<see cref="DocumentIndexer"/>): every <see cref="SearchOptions.Period"/> in every
/// ready organization, and soon after a file is saved in the organization it was saved in. An organization that is behind or
/// fails is logged and left for the next round.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="queue">The organizations with new files.</param>
/// <param name="options">The period and the size of a batch.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DocumentIndexingService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    DocumentIndexQueue queue,
    IOptions<SearchOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<DocumentIndexingService> logger) : BackgroundService
{
    /// <summary>
    /// How many organizations are worked on at once.
    /// </summary>
    private const int Parallelism = 2;

    /// <summary>
    /// Works through a batch of every ready organization. One with more files than a batch is asked for again, after the
    /// others had their turn.
    /// </summary>
    /// <param name="only">The organizations to work on, or <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were read.</returns>
    internal async Task<int> RunOnceAsync(IReadOnlySet<Guid>? only, CancellationToken cancellationToken)
    {
        var total = 0;
        var organizations = (await registry.GetAllAsync(cancellationToken)).Where(o => only is null || only.Contains(o.Id)).ToList();
        await Parallel.ForEachAsync(
            organizations,
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
            async (organization, ct) =>
            {
                var (_, read) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<DocumentIndexer>().RunAsync(ct), ct);
                if (read is { } count)
                {
                    _ = Interlocked.Add(ref total, count);
                    if (count >= options.Value.BatchSize)
                    {
                        // More of its files wait: this process goes on, nobody else is called to them.
                        queue.RequestHere([organization.Id]);
                    }
                }
            });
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
                    nextRound = time.GetUtcNow() + options.Value.Period;
                }

                if (only is not { Count: 0 })
                {
                    var read = await RunOnceAsync(only, stoppingToken);
                    if (read > 0)
                    {
                        LogIndexed(logger, read);
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }

            var wait = nextRound - time.GetUtcNow();
            only = await queue.WaitAsync(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, stoppingToken);
        }
    }

    /// <summary>
    /// Logs the number of files read.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Read the text of {Count} files of documents for the search")]
    private static partial void LogIndexed(ILogger logger, int count);

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Indexing the texts of documents failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
