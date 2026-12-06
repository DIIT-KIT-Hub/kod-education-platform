using ODC.Modules.Communication.Contracts.Dtos;

namespace ODC.Modules.Communication.Contracts.Services;

/// <summary>
/// What other modules may know of the requests to the platform support (master database).
/// </summary>
public interface ITicketFacts
{
    /// <summary>
    /// Reads a request for the notification about something a person did in it.
    /// </summary>
    /// <param name="ticketId">The request.</param>
    /// <param name="actorId">Who acted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when the request is gone.</returns>
    Task<TicketFactsDto?> GetTicketAsync(Guid ticketId, Guid actorId, CancellationToken cancellationToken);
}
