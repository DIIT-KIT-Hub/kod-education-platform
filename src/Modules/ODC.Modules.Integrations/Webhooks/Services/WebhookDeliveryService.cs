using System.Collections.Concurrent;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// Visits the organizations with due deliveries every few seconds, and every ready one once a minute. A suspended or deleted
/// organization is not ready, so nothing of it is sent; its deliveries wait for its return.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">Which organizations work.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="sender">Sends the deliveries.</param>
/// <param name="schedule">Where a delivery is due.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class WebhookDeliveryService(
    OrganizationRegistry registry,
    OrganizationSchema schema,
    OrganizationScopes scopes,
    WebhookSender sender,
    WebhookSchedule schedule,
    TimeProvider time,
    ILogger<WebhookDeliveryService> logger) : BackgroundService
{
    /// <summary>
    /// How many organizations are visited at once: a slow server of one keeps the others waiting less.
    /// </summary>
    private const int Parallelism = 4;

    /// <summary>
    /// How often the due organizations are visited.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often every organization is visited.
    /// </summary>
    private static readonly TimeSpan SweepPeriod = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How often the old deliveries of an organization are deleted.
    /// </summary>
    private static readonly TimeSpan PrunePeriod = TimeSpan.FromHours(6);

    /// <summary>
    /// When the old deliveries of an organization were deleted last.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _pruned = new();

    /// <summary>
    /// When every organization is visited next.
    /// </summary>
    private DateTimeOffset _nextSweep = DateTimeOffset.MinValue;

    /// <summary>
    /// Makes one round.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of attempts made.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var sweep = now >= _nextSweep;
        if (sweep)
        {
            _nextSweep = now + SweepPeriod;
        }

        var due = (await registry.GetAllAsync(cancellationToken)).Where(schema.IsReady).Where(o => schedule.TakeDue(o.Id, now) || sweep).ToList();
        var attempts = 0;
        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken }, async (organization, ct) =>
        {
            // One organization that fails is left out until the next sweep (OrganizationScopes logs it).
            var (_, made) = await scopes.TryRunAsync(organization, services => VisitAsync(services, organization, ct), ct);
            Interlocked.Add(ref attempts, made);
        });
        return attempts;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, time);
        do
        {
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
    [LoggerMessage(Level = LogLevel.Warning, Message = "A round of the webhooks failed; the next one tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Sends what is due in an organization, and now and then deletes its old deliveries.
    /// </summary>
    /// <param name="services">The services of a scope of the organization.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of attempts made.</returns>
    private async Task<int> VisitAsync(IServiceProvider services, Organization organization, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (!_pruned.TryGetValue(organization.Id, out var last) || now - last >= PrunePeriod)
        {
            _pruned[organization.Id] = now;
            await sender.PruneAsync(services.GetRequiredService<OrganizationDbContext>(), cancellationToken);
        }

        return await sender.VisitAsync(services, organization, cancellationToken);
    }
}
