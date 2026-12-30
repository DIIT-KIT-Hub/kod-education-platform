using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Does the exports and imports of every organization: independent consumers that each take one job of the next organization
/// in turn, and one sweep of the databases that finds the jobs no signal told of and takes away what is over. One of the
/// consumers looks for exports first and the others for imports first, so neither waits behind a row of the other.
/// </summary>
/// <param name="registry">The organizations.</param>
/// <param name="scopes">Opens their databases.</param>
/// <param name="schedule">The expected jobs.</param>
/// <param name="kinds">The kinds this version knows.</param>
/// <param name="runner">Runs a job.</param>
/// <param name="options">The settings.</param>
/// <param name="broker">Tells whether signals of other processes come.</param>
/// <param name="role">What this process does.</param>
/// <param name="pause">Waits for the end of a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class BackgroundJobService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    JobSchedule schedule,
    JobKinds kinds,
    JobRunner runner,
    IOptions<JobOptions> options,
    IOptions<BrokerOptions> broker,
    IProcessRole role,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<BackgroundJobService> logger) : BackgroundService
{
    /// <summary>
    /// How often the databases are read by a worker that is told of new jobs.
    /// </summary>
    private static readonly TimeSpan ToldPeriod = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How often what is over is taken away.
    /// </summary>
    private static readonly TimeSpan TidyPeriod = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The pause after a failure of a consumer or a sweep itself.
    /// </summary>
    private static readonly TimeSpan FailurePause = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The directions.
    /// </summary>
    private static readonly JobDirection[] Directions = [JobDirection.Export, JobDirection.Import];

    /// <summary>
    /// Takes one job of the next organization in turn and runs it.
    /// </summary>
    /// <param name="first">The direction looked for first.</param>
    /// <param name="stopping">The stop of the worker.</param>
    /// <returns>Whether an organization was due, whether or not it had a job.</returns>
    internal async Task<bool> RunNextAsync(JobDirection first, CancellationToken stopping)
    {
        if (schedule.Take(first) is not { } next)
        {
            return false;
        }

        // One that is not ready is found again by the sweep once it is.
        if (await registry.FindAsync(next.Organization, stopping) is not { } organization)
        {
            return true;
        }

        var (_, job) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<JobStore>().ClaimAsync(next.Direction, kinds.NamesOf(next.Direction), stopping), stopping);
        if (job is not null)
        {
            await runner.RunAsync(organization, job, stopping);
        }

        await ExpectAsync(organization, next.Direction, stopping);
        return true;
    }

    /// <summary>
    /// Reads every ready organization: when its next jobs are due and, when asked, what is over.
    /// </summary>
    /// <param name="tidies">Whether what is over is taken away too.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task SweepAsync(bool tidies, CancellationToken cancellationToken)
    {
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            foreach (var direction in Directions)
            {
                await ExpectAsync(organization, direction, cancellationToken);
            }

            if (tidies)
            {
                _ = await scopes.TryRunAsync(
                    organization,
                    async services =>
                    {
                        await services.GetRequiredService<JobHygiene>().TidyAsync(cancellationToken);
                        return true;
                    },
                    cancellationToken);
            }
        }
    }

    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => Task.WhenAll([SweepAlwaysAsync(stoppingToken), .. Enumerable.Range(0, options.Value.Concurrency).Select(number => ConsumeAsync(number, stoppingToken))]);

    /// <summary>
    /// Logs a failure of the service itself.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Looking for the background jobs failed; it is tried again")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Takes jobs one after another.
    /// </summary>
    /// <param name="number">The number of the consumer; the first one looks for exports first.</param>
    /// <param name="stopping">The stop of the worker.</param>
    /// <returns>A task.</returns>
    private async Task ConsumeAsync(int number, CancellationToken stopping)
    {
        var first = number == 0 ? JobDirection.Export : JobDirection.Import;
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                // Asked before each job: a maintenance that begins lets nothing new begin.
                await pause.WaitAsync(stopping);
                if (!await RunNextAsync(first, stopping))
                {
                    await schedule.WaitAsync(stopping);
                }
                else if (options.Value.Concurrency == 1)
                {
                    // Alone it takes them by turns, or a row of exports would keep every import waiting.
                    first = first == JobDirection.Export ? JobDirection.Import : JobDirection.Export;
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogFailed(logger, exception);
                await Task.Delay(FailurePause, time, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>
    /// Sweeps the databases for as long as the worker runs: at the start, then every minute, or oftener when nobody tells
    /// this process of new jobs.
    /// </summary>
    /// <param name="stopping">The stop of the worker.</param>
    /// <returns>A task.</returns>
    private async Task SweepAlwaysAsync(CancellationToken stopping)
    {
        var period = role.Role == ProcessRole.All || broker.Value.IsConfigured ? ToldPeriod : options.Value.Period;
        long? tidied = null;
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await pause.WaitAsync(stopping);
                var tidies = tidied is not { } last || time.GetElapsedTime(last) >= TidyPeriod;
                await SweepAsync(tidies, stopping);
                tidied = tidies ? time.GetTimestamp() : tidied;
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogFailed(logger, exception);
            }

            await Task.Delay(period, time, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <summary>
    /// Asks a database when its next job of a direction is due and remembers it.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="direction">The direction.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task ExpectAsync(Organization organization, JobDirection direction, CancellationToken cancellationToken)
    {
        var (_, due) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<JobStore>().FindDueAsync(direction, kinds.NamesOf(direction), cancellationToken), cancellationToken);
        if (due is { } wait)
        {
            schedule.Expect(organization.Id, direction, wait);
        }
    }
}
