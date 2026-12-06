namespace ODC.SharedKernel.Events;

/// <summary>
/// A domain event another module reacts to. It is written to the outbox of the database its change was saved in, in
/// the same save, and delivered at least once: right after the request succeeded and, should that fail or the process
/// stop, by the outbox dispatcher. Its handlers therefore get only what the event carries (no current user, no
/// request) and must tolerate a second delivery. Every one names itself with <see cref="IntegrationEventAttribute"/>.
/// </summary>
#pragma warning disable CA1040 // A marker interface: the outbox finds the integration events by it.
public interface IIntegrationEvent : IDomainEvent;
#pragma warning restore CA1040
