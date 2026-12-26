using System.Collections.Concurrent;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// What waits for somebody's attention, counted by organization, as this process last read it. One that has just started, or
/// that never runs the work, knows nothing by itself: until a round of its own finished an organization,
/// <see cref="OrganizationAlertsHealthCheck"/> asks that organization's database.
/// </summary>
internal abstract class OrganizationAlerts
{
    /// <summary>
    /// How long an answer of the databases is enough: the readiness is asked every few seconds.
    /// </summary>
    public static readonly TimeSpan ReadingInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The counts.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, int> _open = new();

    /// <summary>
    /// The organizations a round of this process finished: from then on every round brings their count up to date.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, bool> _checked = new();

    /// <summary>
    /// When the databases were last asked, in ticks of UTC.
    /// </summary>
    private long _readAt;

    /// <summary>
    /// Gets how many there are in all.
    /// </summary>
    public int Total => _open.Values.Sum();

    /// <summary>
    /// Whether a round of this process finished an organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>Whether it did.</returns>
    public bool IsChecked(Guid organizationId) => _checked.ContainsKey(organizationId);

    /// <summary>
    /// Remembers the count of an organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="count">The count.</param>
    public void Set(Guid organizationId, int count) => _open[organizationId] = count;

    /// <summary>
    /// Remembers the count a round of this process found.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="count">The count.</param>
    public void SetChecked(Guid organizationId, int count)
    {
        Set(organizationId, count);
        _checked[organizationId] = true;
    }

    /// <summary>
    /// Forgets the organizations that are gone.
    /// </summary>
    /// <param name="organizations">Those there are.</param>
    public void Keep(IReadOnlySet<Guid> organizations)
    {
        foreach (var id in _open.Keys.Where(id => !organizations.Contains(id)))
        {
            _ = _open.TryRemove(id, out _);
            _ = _checked.TryRemove(id, out _);
        }
    }

    /// <summary>
    /// Takes the turn to ask the databases: one caller at a time, once in <see cref="ReadingInterval"/>.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <returns>Whether the caller asks them.</returns>
    public bool BeginReading(DateTimeOffset now)
    {
        var last = Interlocked.Read(ref _readAt);
        return now.UtcTicks - last >= ReadingInterval.Ticks && Interlocked.CompareExchange(ref _readAt, now.UtcTicks, last) == last;
    }
}
