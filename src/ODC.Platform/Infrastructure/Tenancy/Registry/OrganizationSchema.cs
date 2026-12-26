using System.Collections.Concurrent;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Registry;

/// <summary>
/// The schema every organization's database must have to answer requests: the latest migration of
/// <see cref="Persistence.Contexts.OrganizationDbContext"/>. An organization whose migration failed answers 503, and so
/// does one whose preparation at this start failed otherwise (a missing database, a refused role) although the registry
/// names the latest schema. The failure mark lives in the memory of the running process, while the repair may be made by
/// another one — a resume a different server answered, the operator's <c>migrate</c> or <c>restore</c>, a repair in
/// PostgreSQL itself —, so every process looks again at what it marked
/// (<see cref="Lifecycle.DeferredOrganizationsService"/>) and takes the mark off (<see cref="Prepared"/>) once the database
/// serves. An organization whose lifecycle
/// lock the start could not take in time (<see cref="Deferred"/>, review R4-Y04) is unavailable too, but its preparation is
/// only put off: the background work prepares it once the lock is free, which clears both marks.
/// </summary>
public sealed class OrganizationSchema
{
    /// <summary>
    /// The organizations this process could not prepare (those put off included).
    /// </summary>
    private readonly ConcurrentDictionary<Guid, bool> _failed = new();

    /// <summary>
    /// The organizations whose preparation was put off: another operation held their lifecycle lock.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, bool> _deferred = new();

    /// <summary>
    /// The latest migration, read once.
    /// </summary>
    private readonly Lazy<string> _latest = new(OrganizationDatabaseAdmin.LatestMigration);

    /// <summary>
    /// Gets the latest migration.
    /// </summary>
    public string Latest => _latest.Value;

    /// <summary>
    /// Lists the organizations whose preparation was put off (<see cref="Deferred"/>), for the background work to prepare
    /// and the operator's <c>migrate</c> to name.
    /// </summary>
    /// <returns>Their identifiers, as they are now.</returns>
    public IReadOnlyCollection<Guid> GetDeferredOrganizations() => [.. _deferred.Keys];

    /// <summary>
    /// Lists the organizations whose preparation failed here and is not merely put off, for the background work to look at
    /// again.
    /// </summary>
    /// <returns>Their identifiers, as they are now.</returns>
    public IReadOnlyCollection<Guid> GetFailedOrganizations() => [.. _failed.Keys.Where(id => !_deferred.ContainsKey(id))];

    /// <summary>
    /// Records that an organization's database could not be prepared: it answers 503 until it is prepared again (a start,
    /// a resumption, or the background work, which tries again with growing pauses).
    /// </summary>
    /// <param name="id">The organization.</param>
    public void Failed(Guid id)
    {
        _failed[id] = true;
        _deferred.TryRemove(id, out _);
    }

    /// <summary>
    /// Records that an organization's preparation was put off because another operation held its lifecycle lock longer
    /// than the start waits (review R4-Y04): it answers 503 until the background work prepares it.
    /// </summary>
    /// <param name="id">The organization.</param>
    public void Deferred(Guid id)
    {
        _failed[id] = true;
        _deferred[id] = true;
    }

    /// <summary>
    /// Records that an organization's database was prepared.
    /// </summary>
    /// <param name="id">The organization.</param>
    public void Prepared(Guid id)
    {
        _failed.TryRemove(id, out _);
        _deferred.TryRemove(id, out _);
    }

    /// <summary>
    /// Whether an organization's database has the latest schema.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>Whether it may answer requests.</returns>
    public bool IsCurrent(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return string.Equals(organization.SchemaVersion, Latest, StringComparison.Ordinal) && !_failed.ContainsKey(organization.Id);
    }

    /// <summary>
    /// Whether an organization may be worked in: active (not suspended, being created or deleted) and with the latest
    /// schema. The one check every walk over organizations uses (<see cref="OrganizationScopes.TryRunAsync{T}"/>).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>Whether it is ready.</returns>
    public bool IsReady(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return organization.IsActive && IsCurrent(organization);
    }
}
