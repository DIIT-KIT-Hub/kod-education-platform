using System.Collections.Concurrent;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Leaves a server of a channel alone for a while after it did not answer or asked to wait, so the deliveries of everybody
/// else do not wait for its deadline one after another. In the memory of one server; the hosts come from a short allow-list.
/// </summary>
/// <param name="time">The clock.</param>
internal sealed class ChannelPauses(TimeProvider time)
{
    /// <summary>
    /// The usual pause.
    /// </summary>
    internal static readonly TimeSpan Usual = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The longest pause a server may ask for.
    /// </summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The end of the pause of every host that has one.
    /// </summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _until = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a host is left alone now.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <returns>True while its pause lasts.</returns>
    public bool IsPaused(string host) => _until.TryGetValue(host, out var until) && until > time.GetUtcNow();

    /// <summary>
    /// Leaves a host alone.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="asked">How long it asked to wait, if it did.</param>
    public void Pause(string host, TimeSpan? asked = null)
    {
        var pause = asked is { } wanted && wanted > Usual ? wanted : Usual;
        _until[host] = time.GetUtcNow() + (pause < Longest ? pause : Longest);
    }
}
