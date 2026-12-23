using Microsoft.Extensions.Options;
using ODC.Platform.Security;
using ODC.Platform.Shared.Realtime;

namespace ODC.Web.Realtime;

/// <summary>
/// The live connections of this server with their person and sign-in. It counts those of each person (audit RATE-07): every
/// event of a chat goes to all of them, so one person may have at most <see cref="RateLimitOptions.LiveConnections"/>; a page
/// over the limit works without live updates and asks again with growing pauses. And it closes the connections of a sign-in
/// that ended (review PIPE-04): at once for one ended on this server (<see cref="ILiveSignIns"/>), within
/// <see cref="LiveSignInCheckService.Period"/> for any other.
/// </summary>
/// <param name="options">The limits.</param>
public sealed class LiveConnections(IOptions<RateLimitOptions> options) : ILiveSignIns
{
    /// <summary>
    /// Guards the connections.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The open connections, by their identifier, of each person who has any.
    /// </summary>
    private readonly Dictionary<Guid, Dictionary<string, Connection>> _people = [];

    /// <summary>
    /// Counts a connection that opens.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="signInId">The sign-in it was opened with.</param>
    /// <param name="connectionId">The connection.</param>
    /// <param name="abort">Closes the connection.</param>
    /// <returns><see langword="false"/> when the person has as many as allowed: the connection is not counted.</returns>
    public bool TryAdd(Guid person, Guid signInId, string connectionId, Action abort)
    {
        ArgumentNullException.ThrowIfNull(abort);
        lock (_gate)
        {
            if (!_people.TryGetValue(person, out var open))
            {
                _people[person] = open = new Dictionary<string, Connection>(StringComparer.Ordinal);
            }

            return open.Count < options.Value.LiveConnections && open.TryAdd(connectionId, new Connection(signInId, abort));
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

    /// <summary>
    /// Lists the sign-ins that have a connection open.
    /// </summary>
    /// <returns>The sign-ins, each once.</returns>
    public IReadOnlyCollection<Guid> GetSignIns()
    {
        lock (_gate)
        {
            return [.. _people.Values.SelectMany(static open => open.Values).Select(static c => c.SignInId).Distinct()];
        }
    }

    /// <inheritdoc />
    public void Close(Guid signInId)
    {
        List<Connection> ended;
        lock (_gate)
        {
            ended = [.. _people.Values.SelectMany(static open => open.Values).Where(c => c.SignInId == signInId)];
        }

        Abort(ended);
    }

    /// <inheritdoc />
    public void CloseAll(Guid userId, Guid? exceptSignInId)
    {
        List<Connection> ended;
        lock (_gate)
        {
            ended = _people.TryGetValue(userId, out var open) ? [.. open.Values.Where(c => c.SignInId != exceptSignInId)] : [];
        }

        Abort(ended);
    }

    /// <summary>
    /// Closes connections, outside the lock: each gives its place back when the hub learns that it closed
    /// (<see cref="Remove"/>).
    /// </summary>
    /// <param name="connections">The connections.</param>
    private static void Abort(List<Connection> connections)
    {
        foreach (var connection in connections)
        {
            connection.Abort();
        }
    }

    /// <summary>
    /// An open connection.
    /// </summary>
    /// <param name="SignInId">The sign-in it was opened with.</param>
    /// <param name="Abort">Closes it.</param>
    private sealed record Connection(Guid SignInId, Action Abort);
}
