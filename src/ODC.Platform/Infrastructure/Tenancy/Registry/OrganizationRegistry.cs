using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Registry;

/// <summary>
/// The registry of organizations (master database) kept in memory: up to a hundred rows, read again a minute after the
/// last read or at once after a change on this server (<see cref="Invalidate"/>), with a broker on any. A read is one
/// immutable snapshot; a read that was under way when the registry was invalidated is not kept (it may predate the
/// change) and is done again.
/// </summary>
public sealed class OrganizationRegistry : IDisposable
{
    /// <summary>
    /// How long a read of the registry is used.
    /// </summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Creates the scope of the master database.
    /// </summary>
    private readonly IServiceScopeFactory _scopes;

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly TimeProvider _time;

    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// The signals of the other processes, or none.
    /// </summary>
    private readonly IDisposable? _subscription;

    /// <summary>
    /// Serializes the reads.
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// The last read, or <see langword="null"/> before the first one and after <see cref="Invalidate"/>.
    /// </summary>
    private volatile Snapshot? _snapshot;

    /// <summary>
    /// Counts the invalidations: a read keeps its result only when none happened while it ran.
    /// </summary>
    private long _generation;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationRegistry"/> class.
    /// </summary>
    /// <param name="scopes">Creates the scope of the master database.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public OrganizationRegistry(IServiceScopeFactory scopes, TimeProvider timeProvider, ISignals? signals = null)
    {
        _scopes = scopes;
        _time = timeProvider;
        _signals = signals;
        _subscription = signals?.Subscribe(SignalNames.RegistryChanged, _ => InvalidateHere());
    }

    /// <summary>
    /// Every organization, oldest first.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations.</returns>
    public async Task<IReadOnlyList<Organization>> GetAllAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is { } cached && _time.GetUtcNow() < cached.Expires)
        {
            return cached.Organizations;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            IReadOnlyList<Organization> organizations = [];
            for (var attempt = 0; attempt < 3; attempt++)
            {
                if (_snapshot is { } again && _time.GetUtcNow() < again.Expires)
                {
                    return again.Organizations;
                }

                var generation = Interlocked.Read(ref _generation);
                organizations = await ReadAsync(cancellationToken);
                if (Interlocked.Read(ref _generation) == generation)
                {
                    _snapshot = new Snapshot(organizations, _time.GetUtcNow() + Lifetime);
                    return organizations;
                }
            }

            // Invalidated again and again while reading: use the newest read without keeping it.
            return organizations;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Finds an organization by code (case-insensitive).
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or null.</returns>
    public async Task<Organization?> FindByCodeAsync(string code, CancellationToken cancellationToken)
        => (await GetAllAsync(cancellationToken)).FirstOrDefault(o => string.Equals(o.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Finds an organization by identifier.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or null.</returns>
    public async Task<Organization?> FindAsync(Guid id, CancellationToken cancellationToken)
        => (await GetAllAsync(cancellationToken)).FirstOrDefault(o => o.Id == id);

    /// <inheritdoc />
    public void Dispose()
    {
        _subscription?.Dispose();
        _gate.Dispose();
    }

    /// <summary>
    /// Forgets the last read and any read under way (after an organization was added or changed), and tells the other
    /// processes to do so.
    /// </summary>
    public void Invalidate()
    {
        InvalidateHere();
        _signals?.Publish(SignalNames.RegistryChanged);
    }

    /// <summary>
    /// Forgets the last read and any read under way in this process alone: another one changed something, or a decision
    /// needs the registry as it is now.
    /// </summary>
    public void InvalidateHere()
    {
        Interlocked.Increment(ref _generation);
        _snapshot = null;
    }

    /// <summary>
    /// Reads the registry from the master database.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations, oldest first.</returns>
    private async Task<IReadOnlyList<Organization>> ReadAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        return await master.Organizations.AsNoTracking().OrderBy(static o => o.CreatedAt).ThenBy(static o => o.Code).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// One read of the registry.
    /// </summary>
    /// <param name="Organizations">The organizations, oldest first.</param>
    /// <param name="Expires">When it is read again.</param>
    private sealed record Snapshot(IReadOnlyList<Organization> Organizations, DateTimeOffset Expires);
}
