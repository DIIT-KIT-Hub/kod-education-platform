using System.Collections.Frozen;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// The names of the signals between the processes (<see cref="ISignals"/>): a small fixed set, so a metric may carry them.
/// </summary>
public static class SignalNames
{
    /// <summary>
    /// E-mails reached the queue.
    /// </summary>
    public const string EmailQueued = "email.queued";

    /// <summary>
    /// Outbox messages were written; the identifiers are those of the databases.
    /// </summary>
    public const string OutboxDue = "outbox.due";

    /// <summary>
    /// Deliveries of webhooks were queued; the identifiers are those of the organizations.
    /// </summary>
    public const string WebhookDue = "webhook.due";

    /// <summary>
    /// An organization was registered and waits for its database.
    /// </summary>
    public const string CreationQueued = "creation.queued";

    /// <summary>
    /// A backup was asked for.
    /// </summary>
    public const string BackupRequested = "backup.requested";

    /// <summary>
    /// Documents have files to index; the identifiers are those of the organizations.
    /// </summary>
    public const string IndexDue = "index.due";

    /// <summary>
    /// An act of destruction is to be carried out; the identifiers are those of the organizations.
    /// </summary>
    public const string DestructionDue = "destruction.due";

    /// <summary>
    /// An export or an import was ordered or confirmed (the organizations).
    /// </summary>
    public const string JobDue = "job.due";

    /// <summary>
    /// The registry of organizations changed.
    /// </summary>
    public const string RegistryChanged = "registry.changed";

    /// <summary>
    /// Positions, permissions, roles or memberships changed.
    /// </summary>
    public const string AccessChanged = "access.changed";

    /// <summary>
    /// A sign-in ended.
    /// </summary>
    public const string SignInEnded = "sign-in.ended";

    /// <summary>
    /// The maintenance of the cabinet was planned, changed or ended.
    /// </summary>
    public const string MaintenanceChanged = "maintenance.changed";

    /// <summary>
    /// Every name; a signal with another one is ignored.
    /// </summary>
    internal static readonly FrozenSet<string> All = new[]
    {
        EmailQueued,
        OutboxDue,
        WebhookDue,
        CreationQueued,
        BackupRequested,
        IndexDue,
        DestructionDue,
        JobDue,
        RegistryChanged,
        AccessChanged,
        SignInEnded,
        MaintenanceChanged,
    }.ToFrozenSet(StringComparer.Ordinal);
}
