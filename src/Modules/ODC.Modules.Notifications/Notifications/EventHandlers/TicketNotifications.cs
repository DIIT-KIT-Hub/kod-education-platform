using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the people of a request about it: the handlers about a new one, the other side about a message or a state
/// change, a handler about a request assigned to them.
/// </summary>
/// <param name="facts">Reads the request (the Communication module).</param>
/// <param name="across">Finds who handles requests (in every organization).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class TicketNotifications(ITicketFacts facts, IAcrossOrganizations across, INotifier notifier) :
    IDomainEventHandler<TicketSubmitted>,
    IDomainEventHandler<TicketCommented>,
    IDomainEventHandler<TicketStatusChanged>,
    IDomainEventHandler<TicketAssigned>
{
    /// <inheritdoc />
    public async Task HandleAsync(TicketSubmitted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetTicketAsync(domainEvent.TicketId, domainEvent.AuthorId, cancellationToken) is not { } ticket)
        {
            return;
        }

        await notifier.NotifyWhereTheyWorkAsync(Draft(NotificationKind.TicketCreated, domainEvent.AuthorId, ticket, domainEvent.Description), await GetHandlersAsync(cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(TicketCommented domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetTicketAsync(domainEvent.TicketId, domainEvent.AuthorId, cancellationToken) is not { } ticket)
        {
            return;
        }

        var draft = Draft(NotificationKind.TicketReply, domainEvent.AuthorId, ticket, domainEvent.Preview);
        await notifier.NotifyWhereTheyWorkAsync(draft, await GetCounterpartsAsync(ticket, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(TicketStatusChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetTicketAsync(domainEvent.TicketId, domainEvent.ActorId, cancellationToken) is not { } ticket)
        {
            return;
        }

        var draft = Draft(NotificationKind.TicketStatusChanged, domainEvent.ActorId, ticket, null) with { Code = domainEvent.Status.ToString() };
        await notifier.NotifyWhereTheyWorkAsync(draft, await GetCounterpartsAsync(ticket, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(TicketAssigned domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetTicketAsync(domainEvent.TicketId, domainEvent.ActorId, cancellationToken) is not { } ticket)
        {
            return;
        }

        // Only a person who (still) handles requests: a late delivery may find the right taken away (audit OBJ-05).
        if ((await GetHandlersAsync(cancellationToken)).Contains(domainEvent.AssigneeId))
        {
            await notifier.NotifyWhereTheyWorkAsync(Draft(NotificationKind.TicketAssigned, domainEvent.ActorId, ticket, null), [domainEvent.AssigneeId], cancellationToken);
        }
    }

    /// <summary>
    /// Builds a notification about a request.
    /// </summary>
    /// <param name="kind">What happened.</param>
    /// <param name="actorId">Who did it.</param>
    /// <param name="ticket">The request.</param>
    /// <param name="preview">The start of the text.</param>
    /// <returns>The draft.</returns>
    private static NotificationDraft Draft(NotificationKind kind, Guid actorId, TicketFactsDto ticket, string? preview)
        => new(kind, actorId, ticket.Id, $"№ {ticket.Number} · {ticket.Subject}", preview, $"/requests/{ticket.Id}");

    /// <summary>
    /// Finds who should hear about a message or a change: the author, and the assignee only while they handle requests
    /// (audit OBJ-05: one whose right was taken away stays assigned until another handler takes the request). With nobody
    /// left to hear it — or nobody assigned — every handler does.
    /// </summary>
    /// <param name="ticket">The request, read for the one who acted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private async Task<IReadOnlyCollection<Guid>> GetCounterpartsAsync(TicketFactsDto ticket, CancellationToken cancellationToken)
    {
        if (ticket.Counterparts is { } counterparts && counterparts.All(id => id == ticket.AuthorId))
        {
            return counterparts;
        }

        var handlers = await GetHandlersAsync(cancellationToken);
        var told = ticket.Counterparts?.Where(id => id == ticket.AuthorId || handlers.Contains(id)).ToList();
        return told is { Count: > 0 } ? told : handlers;
    }

    /// <summary>
    /// Lists everyone who handles requests.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private async Task<IReadOnlyCollection<Guid>> GetHandlersAsync(CancellationToken cancellationToken)
        => await across.FindHoldersAsync(Permissions.Tickets.Manage, cancellationToken);
}
