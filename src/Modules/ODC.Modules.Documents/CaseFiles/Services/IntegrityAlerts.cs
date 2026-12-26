using System.Collections.Concurrent;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The failed checks nobody acknowledged (singleton). A process that has just started knows none of them: until its own round
/// finished an organization, <see cref="IntegrityHealthCheck"/> asks that organization's database.
/// </summary>
internal sealed class IntegrityAlerts : OrganizationAlerts
{
    /// <summary>
    /// How long an answer of the databases is enough: the readiness is asked every few seconds.
    /// </summary>
    public static readonly TimeSpan ReadingInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The organizations a round of this process finished: from then on every round brings their count up to date.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, bool> _checked = new();

    /// <summary>
    /// When the databases were last asked, in ticks of UTC.
    /// </summary>
    private long _readAt;

    /// <summary>
    /// Whether a round of this process finished an organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>Whether it did.</returns>
    public bool IsChecked(Guid organizationId) => _checked.ContainsKey(organizationId);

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
