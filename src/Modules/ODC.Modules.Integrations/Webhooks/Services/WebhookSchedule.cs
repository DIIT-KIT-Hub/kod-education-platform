using System.Collections.Concurrent;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// When this server expects a due delivery in an organization, so a round visits only those; a sweep once a minute finds
/// what another server put into a queue.
/// </summary>
internal sealed class WebhookSchedule
{
    /// <summary>
    /// The next expected moment by the organization.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _due = new();

    /// <summary>
    /// Expects a due delivery; the earlier moment stays.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="at">The moment.</param>
    public void Expect(Guid organizationId, DateTimeOffset at) => _due.AddOrUpdate(organizationId, at, (_, known) => known <= at ? known : at);

    /// <summary>
    /// Takes an expectation whose moment came.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>Whether the organization is to be visited.</returns>
    public bool TakeDue(Guid organizationId, DateTimeOffset now)
        => _due.TryGetValue(organizationId, out var at) && at <= now && _due.TryRemove(organizationId, out _);
}
