using System.Collections.Concurrent;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// Visits the organizations with due deliveries every few seconds, and every ready one once a minute. A suspended or deleted
/// organization is not ready, so nothing of it is sent; its deliveries wait for its return. A round starts the visits and
/// waits for none of them (review R10-E04): receivers of one organization that never answer hold its own queue alone.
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
    /// How many organizations are visited at once. A visit waits for the receivers with no connection of a database open, and
    /// one whose receivers never answer takes some forty seconds, so there is room for several such beside the others.
    /// </summary>
    private const int Parallelism = 16;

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
    /// The last visit of every organization; only the rounds, one after another, touch it.
    /// </summary>
    private readonly Dictionary<Guid, Task<int>> _visits = [];

    /// <summary>
    /// The places of the visits under way.
    /// </summary>
    private readonly SemaphoreSlim _places = new(Parallelism, Parallelism);

    /// <summary>
    /// When every organization is visited next.
    /// </summary>
    private DateTimeOffset _nextSweep = DateTimeOffset.MinValue;

    /// <inheritdoc />
    public override void Dispose()
    {
        _places.Dispose();
        base.Dispose();
    }

    /// <summary>
    /// Makes one round: starts a visit of every organization with something due, but the one whose former visit goes on. What
    /// is expected of that one stays expected, for the round after it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token of the server's stop.</param>
    /// <returns>A task that ends once the visits are started.</returns>
    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var sweep = now >= _nextSweep;
        if (sweep)
        {
            _nextSweep = now + SweepPeriod;
        }

        foreach (var organization in (await registry.GetAllAsync(cancellationToken)).Where(schema.IsReady))
        {
            var isUnderWay = _visits.TryGetValue(organization.Id, out var visit) && !visit.IsCompleted;
            if (!isUnderWay && (schedule.TakeDue(organization.Id, now) || sweep))
            {
                _visits[organization.Id] = VisitInTurnAsync(organization, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Waits for the visits under way.
    /// </summary>
    /// <returns>The number of attempts the last visits made.</returns>
    internal async Task<int> FinishVisitsAsync() => (await Task.WhenAll(_visits.Values)).Sum();

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, time);
        try
        {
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
        finally
        {
            // The stop ends the calls; the outcomes of the attempts already made are still written down.
            await FinishVisitsAsync();
        }
    }

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A round of the webhooks failed; the next one tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Visits an organization once a place is free. An organization that fails is left out until the next sweep
    /// (<see cref="OrganizationScopes"/> logs it).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token of the server's stop.</param>
    /// <returns>The number of attempts made; it never fails.</returns>
    private async Task<int> VisitInTurnAsync(Organization organization, CancellationToken cancellationToken)
    {
        try
        {
            await _places.WaitAsync(cancellationToken);
            try
            {
                var (_, made) = await scopes.TryRunAsync(organization, services => VisitAsync(services, organization, cancellationToken), cancellationToken);
                return made;
            }
            finally
            {
                _places.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // The server stops.
            return 0;
        }
    }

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
