using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;

namespace ODC.UnitTests.Support;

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
        Entries.Add((action, details));
        return Task.CompletedTask;
    }

    /// <summary>
    /// Registers this logger (and replaces the default one), watching the saves of the container's databases: an entry they
    /// wrote is not taken back by a later <see cref="Discard"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    public void Register(IServiceCollection services) => services.AddSingleton<IAuditLogger>(provider =>
    {
        _unsaved.Watch(provider.GetService<MasterDbContext>(), provider.GetService<OrganizationDbContext>());
        return this;
    });
}
