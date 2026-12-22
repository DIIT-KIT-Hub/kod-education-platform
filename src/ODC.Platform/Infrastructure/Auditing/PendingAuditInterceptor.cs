using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// Saves the waiting audit entries (<see cref="PendingAudit"/>) with the changes of the database that saves next, in the
/// same transaction (scoped: one per request): an entry of <see cref="AuditTrail.Either"/> goes with whichever saves
/// first, one of a named trail waits for its database. What a platform administrator does in an organization they do not
/// work in (<see cref="OrganizationAccess.Platform"/>) is audited twice: in that organization, and after its save in the
/// platform's trail of the master database with the organization's code in front of the details, so the platform sees
/// every use of its powers even if the organization's trail is lost. While an entry waits, every save of either database
/// records what it changes (<see cref="AuditChanges"/>: the entities before and after), and the first entry written
/// carries the record of the action. Inside a command (<see cref="PendingAudit.Command"/>) nothing that changes data
/// goes unaudited: a save that finds no waiting entry writes one with its own changes — the action of the command's
/// first entry again (a later step of the same action: a rotation's second phase), else
/// <see cref="AuditActions.DataChanged"/> naming the command. The trail is only ever added to, never updated.
/// </summary>
/// <remarks>
/// What a failed save attached is settled when the scope saves next, because only then it shows what the request made
/// of the failure. A request that makes the same save again (<c>AccountSaves</c>: the account read again, everything else
/// still tracked) kept the entry added in its context: it waits again and goes with the repeated save, once (review
/// R1-Y04). A request that threw the attempt away (<c>DiscardChanges</c>, a cleared change tracker: a signature attached
/// again to the document as another signer left it) no longer tracks the entry: it belongs to the attempt and goes with
/// it, since the new attempt adds an entry of its own (review R1-Z02: giving it back left two "document signed" entries of
/// one signature). A request whose attempt leaves its other changes in place but adds its entries anew — a transaction
/// run again — says so itself (<see cref="IAuditLogger.Discard"/>, review R2-Z02).
/// </remarks>
/// <param name="pending">The waiting entries.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="scopes">Creates the scope of the master copy.</param>
/// <param name="currentUser">The signed-in user (the author of an entry the command did not add).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="metrics">The cabinet's metrics: the entries written (none in a container without them).</param>
internal sealed class PendingAuditInterceptor(
    PendingAudit pending,
    OrganizationContext organization,
    IServiceScopeFactory scopes,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    OdcMetrics? metrics = null) : SaveChangesInterceptor
{
    /// <summary>
    /// The entries saved in an organization that the platform's trail still has to get.
    /// </summary>
    private List<AuditEntry> _platform = [];

    /// <summary>
    /// The changes of the save under way (forgotten if it fails).
    /// </summary>
    private List<AuditChange> _saving = [];

    /// <summary>
    /// The entries the save under way added to its context, with their trails (<see langword="null"/> for an entry the
    /// save made itself, which a save made again makes again).
    /// </summary>
    private List<(AuditEntry Entry, AuditTrail? Trail)> _attached = [];

    /// <summary>
    /// The changes collected before the save under way that its first entry records.
    /// </summary>
    private List<AuditChange> _recorded = [];

    /// <summary>
    /// The entry the command had written first before the save under way.
    /// </summary>
    private AuditEntry? _writtenBefore;

    /// <summary>
    /// The context whose last save failed or was cancelled, until the scope saves next: what that save attached is settled
    /// then, before the next save takes its entries. EF Core reports a lost race on a concurrency token as an event of its
    /// own (<c>OptimisticConcurrencyException</c>), never through <c>SaveChangesFailed</c>, and in the middle of the
    /// failing save; a cancelled save has an event of its own too.
    /// </summary>
    private DbContext? _failed;

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        SettleFailure();
        Attach(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        SettleFailure();
        Attach(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override InterceptionResult ThrowingConcurrencyException(ConcurrencyExceptionEventData eventData, InterceptionResult result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        _failed = eventData.Context;
        return base.ThrowingConcurrencyException(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(ConcurrencyExceptionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        _failed = eventData.Context;
        return base.ThrowingConcurrencyExceptionAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        CountWritten(eventData);
        await CopyToPlatformAsync(cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        CountWritten(eventData);
        CopyToPlatformAsync(CancellationToken.None).GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        _failed = eventData.Context;
        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        _failed = eventData.Context;
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    /// <inheritdoc />
    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        _failed = eventData.Context;
        base.SaveChangesCanceled(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        _failed = eventData.Context;
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    /// <summary>
    /// Takes an entry a failed save added out of its context.
    /// </summary>
    /// <param name="context">The context whose save failed.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>Whether the context still held it as added; <see langword="false"/> when the request discarded the attempt
    /// with its changes.</returns>
    private static bool TakeBack(DbContext context, AuditEntry entry)
    {
        try
        {
            var tracked = context.Entry(entry);
            if (tracked.State != EntityState.Added)
            {
                return false;
            }

            tracked.State = EntityState.Detached;
            return true;
        }
        catch (ObjectDisposedException)
        {
            // A context already disposed saves nothing again: its entries go with the scope's next save.
            return true;
        }
    }

    /// <summary>
    /// The account a save changes, when it changes exactly one.
    /// </summary>
    /// <param name="context">The context that is saving.</param>
    /// <returns>The account, or null.</returns>
    private static User? OnlyAccount(DbContext context)
        => context.ChangeTracker.Entries<User>().Where(static e => e.State == EntityState.Modified).Take(2).ToList() is [var only] ? only.Entity : null;

    /// <summary>
    /// Cuts a name or a key to the 64 characters of its column (a composite key can be longer).
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value, at most 64 characters long.</returns>
    private static string? Fit(string? value) => value is { Length: > 64 } ? value[..64] : value;

    /// <summary>
    /// The entry of a save inside a command that found no waiting entry: a later step of the action the command already
    /// wrote (same action and details), else a change of data naming the command. Either way the entry names the entity
    /// of this save — one of the kind the action is about when the save changes one, else its first — never the entity
    /// of an earlier save (an import of 300 people leaves 300 entries, each with its person). A request nobody is signed
    /// in for yet (the steps of a sign-in, an activation) is audited under the account it changes, like the entries those
    /// commands add themselves. A reaction to an event is audited as the system: no person, no address.
    /// </summary>
    /// <param name="context">The context that is saving.</param>
    /// <param name="command">The name of the command or of the reaction.</param>
    /// <param name="changes">What the save changes.</param>
    /// <returns>The entry.</returns>
    private AuditEntry Unannounced(DbContext context, string command, List<AuditChange> changes)
    {
        var first = pending.Written;
        var subject = (first?.EntityType is { } kind ? changes.Find(c => c.Entity == kind) : null) ?? changes[0];
        var person = !pending.IsReaction;
        var account = person && currentUser.Id is null && first?.UserId is null ? OnlyAccount(context) : null;
        return new AuditEntry(
            timeProvider.GetUtcNow(),
            first?.Action ?? AuditActions.DataChanged,
            person ? currentUser.Id ?? first?.UserId ?? account?.Id : null,
            person ? currentUser.DisplayName ?? first?.UserName ?? account?.FullName : null,
            Fit(subject.Entity),
            Fit(subject.Key),
            first?.Details ?? command,
            person ? currentUser.IpAddress : null,
            OdcTelemetry.CurrentTraceId(),
            person ? currentUser.UserAgent : null);
    }

    /// <summary>
    /// Counts the entries a save wrote (<c>odc.audit.entries</c>): a trail that stops growing while the cabinet is used
    /// is a failure of the audit to look into.
    /// </summary>
    /// <param name="eventData">The save.</param>
    private void CountWritten(SaveChangesCompletedEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (metrics is not null && _attached.Count > 0)
        {
            metrics.RecordAuditEntries(eventData.Context is OrganizationDbContext ? "organization" : "platform", _attached.Count);
        }
    }

    /// <summary>
    /// Adds the waiting entries to the context that is saving (and remembers the platform's copies).
    /// </summary>
    /// <param name="context">The context.</param>
    private void Attach(DbContext? context)
    {
        _saving = [];
        _attached = [];
        _recorded = [];
        _writtenBefore = pending.Written;
        if (context?.Model.FindEntityType(typeof(AuditEntry)) is null)
        {
            return;
        }

        List<AuditEntry> entries;
        if (pending.HasEntries)
        {
            _saving = AuditChanges.Describe(context.ChangeTracker);
            pending.Collect(_saving);
            var taken = pending.TakeFor(context is OrganizationDbContext ? AuditTrail.Organization : AuditTrail.Platform);
            if (taken.Count == 0)
            {
                return;
            }

            entries = [.. taken.Select(static e => e.Entry)];
            _attached = [.. taken.Select(static e => (e.Entry, (AuditTrail?)e.Trail))];
            var recorded = pending.TakeChanges();
            _recorded = [.. recorded.Where(c => !_saving.Contains(c))];
            entries[0].RecordChanges(AuditChanges.Write(recorded));
        }
        else if (pending.Command is { } command && AuditChanges.Describe(context.ChangeTracker) is { Count: > 0 } changes)
        {
            var entry = Unannounced(context, command, changes);
            entry.RecordChanges(AuditChanges.Write(changes));
            entries = [entry];
            _attached = [(entry, null)];
        }
        else
        {
            return;
        }

        pending.Written ??= entries[0];
        context.Set<AuditEntry>().AddRange(entries);
        if (context is OrganizationDbContext && organization is { Access: OrganizationAccess.Platform, Current: { } here })
        {
            _platform.AddRange(entries.Select(e => e.CopyFor(here.Code)));
        }
    }

    /// <summary>
    /// Settles the scope's last save when it failed, before the next one (see the remarks of the class): the entries leave
    /// the change tracker — the next save would otherwise write them besides its own —, those the request kept tracked
    /// wait again, those it discarded are forgotten, the changes recorded by the saves that succeeded before stay the
    /// record of the entry written next, and the command's first entry is the one before the failed save.
    /// </summary>
    private void SettleFailure()
    {
        var discarded = pending.TakeDiscard();
        if (_failed is not { } context)
        {
            return;
        }

        _failed = null;
        _platform = [];
        var kept = new List<(AuditEntry Entry, AuditTrail Trail)>();
        foreach (var (entry, trail) in _attached)
        {
            if (TakeBack(context, entry) && !discarded && trail is { } waiting)
            {
                kept.Add((entry, waiting));
            }
        }

        pending.Return(kept, discarded ? [] : _recorded);
        if (_attached.Count > 0)
        {
            pending.Written = _writtenBefore;
        }

        pending.Forget(_saving);
        _saving = [];
        _attached = [];
        _recorded = [];
    }

    /// <summary>
    /// Writes the platform's copies after the organization saved its entries.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CopyToPlatformAsync(CancellationToken cancellationToken)
    {
        if (_platform.Count == 0)
        {
            return;
        }

        var copies = _platform;
        _platform = [];
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        master.AuditEntries.AddRange(copies);
        await master.SaveChangesAsync(cancellationToken);
    }
}
