using System.Collections.Concurrent;
using ODC.Platform.Infrastructure.Broker;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// When this server expects a due delivery in an organization, so a round visits only those; a sweep once a minute finds
/// what another server put into a queue. With a broker a new delivery is announced to the other processes.
/// </summary>
internal sealed class WebhookSchedule
{
    /// <summary>
    /// The most organizations another process may name (far above any cabinet).
    /// </summary>
    private const int MaxOrganizations = 10_000;

    /// <summary>
    /// The next expected moment by the organization.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _due = new();

    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebhookSchedule"/> class.
    /// </summary>
    /// <param name="time">The clock (the system's without one).</param>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public WebhookSchedule(TimeProvider? time = null, ISignals? signals = null)
    {
        _signals = signals;
        var clock = time ?? TimeProvider.System;
        _ = signals?.Subscribe(SignalNames.WebhookDue, ids => ExpectFromOthers(ids, clock.GetUtcNow()));
    }

    /// <summary>
    /// Expects a due delivery; the earlier moment stays.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="at">The moment.</param>
    public void Expect(Guid organizationId, DateTimeOffset at) => _due.AddOrUpdate(organizationId, at, (_, known) => known <= at ? known : at);

    /// <summary>
    /// Expects a delivery this process has just queued, and tells the other processes about it.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="at">The moment.</param>
    public void Announce(Guid organizationId, DateTimeOffset at)
    {
        Expect(organizationId, at);
        _signals?.Publish(SignalNames.WebhookDue, organizationId);
    }

    /// <summary>
    /// Takes an expectation whose moment came.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>Whether the organization is to be visited.</returns>
    public bool TakeDue(Guid organizationId, DateTimeOffset now)
        => _due.TryGetValue(organizationId, out var at) && at <= now && _due.TryRemove(organizationId, out _);

    /// <summary>
    /// Expects deliveries another process announced.
    /// </summary>
    /// <param name="organizationIds">The organizations it named.</param>
    /// <param name="at">The moment.</param>
    private void ExpectFromOthers(IReadOnlyList<Guid> organizationIds, DateTimeOffset at)
    {
        foreach (var id in organizationIds.TakeWhile(_ => _due.Count < MaxOrganizations))
        {
            Expect(id, at);
        }
    }
}
