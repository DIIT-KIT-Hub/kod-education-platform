using ODC.Web.Infrastructure.Tenancy;
using ODC.Web.Messaging;
using ODC.Web.Modules.Communication.Contracts;
using ODC.Web.Modules.Notifications.Domain;
using ODC.Web.Shared.Domain.Access;

namespace ODC.Web.Modules.Notifications.Reactions;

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
        if (await facts.TicketAsync(domainEvent.TicketId, domainEvent.AuthorId, cancellationToken) is not { } ticket)
        {
            return;
        }

        await notifier.NotifyWhereTheyWorkAsync(Draft(NotificationKind.TicketCreated, domainEvent.AuthorId, ticket, domainEvent.Description), await HandlersAsync(cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(TicketCommented domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.TicketAsync(domainEvent.TicketId, domainEvent.AuthorId, cancellationToken) is not { } ticket)
        {
            return;
        }

        var draft = Draft(NotificationKind.TicketReply, domainEvent.AuthorId, ticket, domainEvent.Preview);
        await notifier.NotifyWhereTheyWorkAsync(draft, await CounterpartsAsync(ticket, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(TicketStatusChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.TicketAsync(domainEvent.TicketId, domainEvent.ActorId, cancellationToken) is not { } ticket)
        {
            return;
        }

        var draft = Draft(NotificationKind.TicketStatusChanged, domainEvent.ActorId, ticket, null) with { Code = domainEvent.Status.ToString() };
        await notifier.NotifyWhereTheyWorkAsync(draft, await CounterpartsAsync(ticket, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(TicketAssigned domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.TicketAsync(domainEvent.TicketId, domainEvent.ActorId, cancellationToken) is not { } ticket)
        {
            return;
        }

        await notifier.NotifyWhereTheyWorkAsync(Draft(NotificationKind.TicketAssigned, domainEvent.ActorId, ticket, null), [domainEvent.AssigneeId], cancellationToken);
    }

    /// <summary>
    /// Builds a notification about a request.
    /// </summary>
    /// <param name="kind">What happened.</param>
    /// <param name="actorId">Who did it.</param>
    /// <param name="ticket">The request.</param>
    /// <param name="preview">The start of the text.</param>
    /// <returns>The draft.</returns>
    private static NotificationDraft Draft(NotificationKind kind, Guid actorId, TicketFacts ticket, string? preview)
        => new(kind, actorId, ticket.Id, $"№ {ticket.Number} · {ticket.Subject}", preview, $"/requests/{ticket.Id}");

    /// <summary>
    /// Finds who should hear about a message or a change (every handler while nobody has the request).
    /// </summary>
    /// <param name="ticket">The request, read for the one who acted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private async Task<IReadOnlyCollection<Guid>> CounterpartsAsync(TicketFacts ticket, CancellationToken cancellationToken)
        => ticket.Counterparts ?? await HandlersAsync(cancellationToken);

    /// <summary>
    /// Lists everyone who handles requests.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private async Task<IReadOnlyCollection<Guid>> HandlersAsync(CancellationToken cancellationToken)
        => await across.HoldersAsync(Permissions.Tickets.Manage, cancellationToken);
}
