using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;

namespace ODC.Testing.Tools;

/// <summary>
/// An audit logger that records the events.
/// </summary>
internal sealed class RecordingAudit : IAuditLogger
{
    /// <summary>
    /// The entries no save has written yet.
    /// </summary>
    private readonly UnsavedEntries<(string Action, string? Details)> _unsaved;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordingAudit"/> class.
    /// </summary>
    public RecordingAudit() => _unsaved = new(Entries);

    /// <summary>Gets the events in order (action and details).</summary>
    public List<(string Action, string? Details)> Entries { get; } = [];

    /// <summary>
    /// Gets the recorded actions.
    /// </summary>
    /// <returns>The actions.</returns>
    public IReadOnlyList<string> Actions() => [.. Entries.Select(static e => e.Action)];

    /// <inheritdoc />
    public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either) => _unsaved.Add((action, details), trail);

    /// <inheritdoc />
    public void AddFor(string action, Guid userId, string? userName, string? details = null) => _unsaved.Add((action, details), AuditTrail.Platform);

    /// <inheritdoc />
    public void Discard() => _unsaved.Discard();

    /// <inheritdoc />
    public Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken)
    {
        lock (Entries)
        {
            Entries.Add((action, details));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Registers this logger (and replaces the default one) for every scope, watching the saves of its databases: an entry
    /// they wrote is not taken back by a later <see cref="Discard"/>. An entry written at once saves what waits in the master
    /// database with it, like the cabinet's own logger: an e-mail queued before it is written by that save.
    /// </summary>
    /// <param name="services">The services.</param>
    public void Register(IServiceCollection services) => services.AddScoped<IAuditLogger>(provider =>
    {
        var master = provider.GetService<MasterDbContext>();
        _unsaved.Watch(master, provider.GetService<OrganizationDbContext>());
        return new InScope(this, master);
    });

    /// <summary>
    /// The logger of one scope.
    /// </summary>
    /// <param name="audit">The recorder every scope shares.</param>
    /// <param name="master">The master database of the scope, when it has one.</param>
    private sealed class InScope(RecordingAudit audit, MasterDbContext? master) : IAuditLogger
    {
        /// <inheritdoc />
        public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
            => audit.Add(action, entityType, entityId, details, trail);

        /// <inheritdoc />
        public void AddFor(string action, Guid userId, string? userName, string? details = null) => audit.AddFor(action, userId, userName, details);

        /// <inheritdoc />
        public void Discard() => audit.Discard();

        /// <inheritdoc />
        public async Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken)
        {
            if (master is not null)
            {
                // Like the cabinet's own logger, whatever became of the client.
                await master.SaveChangesAsync(CancellationToken.None);
            }

            await audit.WriteAsync(action, userId, userName, details, cancellationToken);
        }
    }
}
