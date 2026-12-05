using ODC.Web.Shared.Kernel;

namespace ODC.Web.Modules.Communication.Contracts;

/// <summary>
/// A new request was submitted.
/// </summary>
/// <param name="TicketId">The request.</param>
/// <param name="AuthorId">The author.</param>
/// <param name="Description">The description (its first message).</param>
[IntegrationEvent("communication.ticket-submitted")]
public sealed record TicketSubmitted(Guid TicketId, Guid AuthorId, string Description) : IIntegrationEvent;
