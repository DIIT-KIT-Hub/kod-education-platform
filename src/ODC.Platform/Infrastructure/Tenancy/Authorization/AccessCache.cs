using Microsoft.Extensions.Caching.Memory;
using ODC.Platform.Infrastructure.Broker;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// Keeps who works where and with which permissions for a minute (every request needs them). Any change of positions,
/// individual permissions, roles or memberships on this server starts a new generation, so the next request reads them
/// again; another server sees the change within the minute, with a broker at once.
/// </summary>
public sealed class AccessCache
{
    /// <summary>
    /// How long an entry is used.
    /// </summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The memory cache.
    /// </summary>
    private readonly IMemoryCache _cache;

    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// The current generation.
    /// </summary>
    private long _generation;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccessCache"/> class.
    /// </summary>
    /// <param name="cache">The memory cache.</param>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public AccessCache(IMemoryCache cache, ISignals? signals = null)
    {
        _cache = cache;
        _signals = signals;
        _ = signals?.Subscribe(SignalNames.AccessChanged, _ => ChangedHere());
    }

    /// <summary>
    /// Gets a cached value or computes it.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="key">The key (without the generation).</param>
    /// <param name="compute">Computes the value.</param>
    /// <returns>The value.</returns>
    public async Task<T> GetAsync<T>(string key, Func<Task<T>> compute)
    {
        ArgumentNullException.ThrowIfNull(compute);
        var full = $"odc:access:{Interlocked.Read(ref _generation)}:{key}";
        if (_cache.TryGetValue(full, out T? found) && found is not null)
        {
            return found;
        }

        var value = await compute();
        _cache.Set(full, value, Lifetime);
        return value;
    }

    /// <summary>
    /// Forgets everything (after positions, permissions, roles or memberships changed).
    /// </summary>
    public void Changed()
    {
        ChangedHere();
        _signals?.Publish(SignalNames.AccessChanged);
    }

    /// <summary>
    /// Forgets everything this process keeps.
    /// </summary>
    private void ChangedHere() => Interlocked.Increment(ref _generation);
}
