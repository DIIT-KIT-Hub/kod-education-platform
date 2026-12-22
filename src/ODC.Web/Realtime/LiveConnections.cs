using Microsoft.Extensions.Options;
using ODC.Platform.Security;

namespace ODC.Web.Realtime;

/// <summary>
/// Counts the live connections of each person on this server (audit RATE-07): every event of a chat goes to all of them, so
/// one person may have at most <see cref="RateLimitOptions.LiveConnections"/>. A page over the limit works without live
/// updates and asks again with growing pauses.
/// </summary>
/// <param name="options">The limits.</param>
public sealed class LiveConnections(IOptions<RateLimitOptions> options)
{
    /// <summary>
    /// Guards the connections.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The open connections of each person who has any.
    /// </summary>
    private readonly Dictionary<Guid, HashSet<string>> _people = [];

    /// <summary>
    /// Counts a connection that opens.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="connectionId">The connection.</param>
    /// <returns><see langword="false"/> when the person has as many as allowed: the connection is not counted.</returns>
    public bool TryAdd(Guid person, string connectionId)
    {
        lock (_gate)
        {
            if (!_people.TryGetValue(person, out var open))
            {
                _people[person] = open = new HashSet<string>(StringComparer.Ordinal);
            }

            return open.Count < options.Value.LiveConnections && open.Add(connectionId);
        }
    }

    /// <summary>
    /// Forgets a connection that closed; one that was never counted changes nothing.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="connectionId">The connection.</param>
    public void Remove(Guid person, string connectionId)
    {
        lock (_gate)
        {
            if (_people.TryGetValue(person, out var open) && open.Remove(connectionId) && open.Count == 0)
            {
                _people.Remove(person);
            }
        }
    }

    /// <summary>
    /// Whether a person has as many connections as allowed.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns>The result.</returns>
    public bool IsFull(Guid person)
    {
        lock (_gate)
        {
            return _people.TryGetValue(person, out var open) && open.Count >= options.Value.LiveConnections;
        }
    }
}
