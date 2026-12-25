using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// Writes the integration events raised before a save into the outbox of the database being saved, in the same save:
/// those of the tracked entities and, for the organization's database (the master one when the request has no
/// organization), those a slice raised through <see cref="DomainEvents"/>. Only a save that succeeded hands its messages to
/// <see cref="OutboxLedger"/>, which the request delivers once it succeeded: the messages of a failed save stay in the
/// context and count only if a later save (a retry of the slice) writes them. A save that wrote messages — these, or rows
/// of <see cref="OutboxMessage"/> added to the context directly — tells <see cref="OutboxSchedule"/> when they become the
/// dispatcher's.
/// </summary>
/// <param name="domainEvents">The events the request's slices raised.</param>
/// <param name="ledger">The messages the request wrote.</param>
/// <param name="organization">The request's organization.</param>
/// <param name="time">The clock.</param>
/// <param name="schedule">When each database's outbox may have a message due.</param>
internal sealed class OutboxInterceptor(DomainEvents domainEvents, OutboxLedger ledger, OrganizationContext organization, TimeProvider time, OutboxSchedule schedule) : SaveChangesInterceptor
{
    /// <summary>
    /// The messages added to a save that has not succeeded yet.
    /// </summary>
    private readonly List<(DbContext Database, OutboxMessage Message, IIntegrationEvent Event)> _pending = [];

    /// <summary>
    /// The messages added to a save directly (not from an event raised in this scope): only their time is planned.
    /// </summary>
    private readonly List<(DbContext Database, OutboxMessage Message)> _added = [];

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Capture(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Capture(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Commit(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Commit(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>
    /// Hands the messages a successful save wrote to the ledger.
    /// </summary>
    /// <param name="context">The context that was saved.</param>
    private void Commit(DbContext? context)
    {
        DateTimeOffset? due = null;
        foreach (var written in _pending.Where(p => ReferenceEquals(p.Database, context) && p.Database.Entry(p.Message).State == EntityState.Unchanged).ToList())
        {
            ledger.Add(written.Database, written.Message, written.Event);
            _pending.Remove(written);
            due = due <= written.Message.NextAttemptAt ? due : written.Message.NextAttemptAt;
        }

        foreach (var added in _added.Where(p => ReferenceEquals(p.Database, context) && p.Database.Entry(p.Message).State == EntityState.Unchanged).ToList())
        {
            _added.Remove(added);
            due = due <= added.Message.NextAttemptAt ? due : added.Message.NextAttemptAt;
        }

        if (due is { } at)
        {
            // Once for the whole save: with a broker it is a signal to the other processes.
            schedule.Announce(context is OrganizationDbContext ? organization.Require().Id : OutboxSchedule.Master, at);
        }
    }

    /// <summary>
    /// Adds the outbox messages of the events raised so far to the context being saved.
    /// </summary>
    /// <param name="context">The context.</param>
    private void Capture(DbContext? context)
    {
        if (context is not (MasterDbContext or OrganizationDbContext))
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<OutboxMessage>().Where(static e => e.State == EntityState.Added))
        {
            if (!_pending.Exists(p => p.Message == entry.Entity) && !_added.Exists(p => p.Message == entry.Entity))
            {
                _added.Add((context, entry.Entity));
            }
        }

        var events = context.ChangeTracker.Entries<Entity>().SelectMany(static e => e.Entity.TakeIntegrationEvents()).ToList();
        if (context is OrganizationDbContext || organization.Current is null)
        {
            events.AddRange(domainEvents.TakeIntegrationEvents());
        }

        var now = time.GetUtcNow();
        foreach (var integrationEvent in IntegrationEventOrder.Sort(events))
        {
            var message = IntegrationEvents.ToMessage(integrationEvent, now, ledger.Batch);
            context.Add(message);
            _pending.Add((context, message, integrationEvent));
        }
    }
}
