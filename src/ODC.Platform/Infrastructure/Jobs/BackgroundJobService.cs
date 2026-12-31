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
/// consumers looks for exports first and the others for imports first, so neither waits behind a row of the other; the long
/// exports have a consumer of their own, so a register of a million rows holds back nothing else.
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
    /// The lanes of the consumer of the long exports.
    /// </summary>
    private static readonly JobLane[] Large = [JobLane.LargeExports];

    /// <summary>
    /// The lanes of a consumer that looks for exports first.
    /// </summary>
    private static readonly JobLane[] ExportsFirst = [JobLane.Exports, JobLane.Imports];

    /// <summary>
    /// The lanes of a consumer that looks for imports first.
    /// </summary>
    private static readonly JobLane[] ImportsFirst = [JobLane.Imports, JobLane.Exports];

    /// <summary>
    /// Takes one job of the next organization in turn and runs it.
    /// </summary>
    /// <param name="lanes">The lanes of the consumer, the one looked into first at the beginning.</param>
    /// <param name="stopping">The stop of the worker.</param>
    /// <returns>Whether an organization was due, whether or not it had a job.</returns>
    internal async Task<bool> RunNextAsync(IReadOnlyList<JobLane> lanes, CancellationToken stopping)
    {
        if (schedule.Take(lanes) is not { } next)
        {
            return false;
        }

        // One that is not ready is found again by the sweep once it is.
        if (await registry.FindAsync(next.Organization, stopping) is not { } organization)
        {
            return true;
        }

        var (isAsked, job) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<JobStore>().ClaimAsync(next.Lane, NamesOf(next.Lane), stopping), stopping);
        if (!isAsked)
        {
            // A database that is read but takes no write still says that a job is due: asked again at once, it would be asked
            // without end, with a line of the log each time (review R12-F03).
            schedule.Expect(organization.Id, next.Lane, FailurePause);
            return true;
        }

        if (job is not null)
        {
            await runner.RunAsync(organization, job, stopping);
        }

        await ExpectAsync(organization, next.Lane, stopping);
        if (job is not null && next.Lane == JobLane.Exports)
        {
            // It may have turned out to be a long one.
            await ExpectAsync(organization, JobLane.LargeExports, stopping);
        }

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
            foreach (var lane in Enum.GetValues<JobLane>())
            {
                await ExpectAsync(organization, lane, cancellationToken);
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
        => Task.WhenAll(
            [
                SweepAlwaysAsync(stoppingToken),
                ConsumeAsync(Large, stoppingToken),
                .. Enumerable.Range(0, options.Value.Concurrency).Select(number => ConsumeAsync(number == 0 ? ExportsFirst : ImportsFirst, stoppingToken)),
            ]);

    /// <summary>
    /// Logs a failure of the service itself.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Looking for the background jobs failed; it is tried again")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// The kinds this version knows of those that wait in a lane.
    /// </summary>
    /// <param name="lane">The lane.</param>
    /// <returns>Their names.</returns>
    private string[] NamesOf(JobLane lane) => kinds.NamesOf(lane == JobLane.Imports ? JobDirection.Import : JobDirection.Export);

    /// <summary>
    /// Takes jobs one after another.
    /// </summary>
    /// <param name="lanes">Its lanes, the one looked into first at the beginning.</param>
    /// <param name="stopping">The stop of the worker.</param>
    /// <returns>A task.</returns>
    private async Task ConsumeAsync(JobLane[] lanes, CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                // Asked before each job: a maintenance that begins lets nothing new begin.
                await pause.WaitAsync(stopping);
                if (!await RunNextAsync(lanes, stopping))
                {
                    await schedule.WaitAsync(lanes, stopping);
                }
                else if (options.Value.Concurrency == 1 && lanes.Length > 1)
                {
                    // Alone it takes them by turns, or a row of exports would keep every import waiting.
                    lanes = lanes[0] == JobLane.Exports ? ImportsFirst : ExportsFirst;
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                // Out of memory too (review R12-F02): what the job took is free by now, and a consumer that ended here would
                // leave its lanes without one until a restart, unnoticed. The job itself has only a few attempts.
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
            catch (Exception exception)
            {
                LogFailed(logger, exception);
            }

            await Task.Delay(period, time, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <summary>
    /// Asks a database when its next job of a lane is due and remembers it.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="lane">The lane.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task ExpectAsync(Organization organization, JobLane lane, CancellationToken cancellationToken)
    {
        var (_, due) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<JobStore>().FindDueAsync(lane, NamesOf(lane), cancellationToken), cancellationToken);
        if (due is { } wait)
        {
            schedule.Expect(organization.Id, lane, wait);
        }
    }
}
