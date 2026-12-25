using System.Collections.Concurrent;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The failed checks nobody acknowledged, by organization, as this server last read them (singleton).
/// </summary>
internal sealed class IntegrityAlerts
{
    /// <summary>
    /// The counts.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, int> _open = new();

    /// <summary>
    /// Gets how many there are in all.
    /// </summary>
    public int Total => _open.Values.Sum();

    /// <summary>
    /// Remembers the count of an organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="count">The count.</param>
    public void Set(Guid organizationId, int count) => _open[organizationId] = count;

    /// <summary>
    /// Forgets the organizations that are gone.
    /// </summary>
    /// <param name="organizations">Those there are.</param>
    public void Keep(IReadOnlySet<Guid> organizations)
    {
        foreach (var id in _open.Keys.Where(id => !organizations.Contains(id)))
        {
            _ = _open.TryRemove(id, out _);
        }
    }
}
