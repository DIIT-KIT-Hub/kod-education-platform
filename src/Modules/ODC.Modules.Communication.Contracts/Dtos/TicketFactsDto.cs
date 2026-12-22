namespace ODC.Modules.Communication.Contracts.Dtos;

/// <summary>
/// A request to the platform support, as a notification tells about it.
/// </summary>
/// <param name="Id">The request.</param>
/// <param name="Number">Its number.</param>
/// <param name="Subject">Its subject.</param>
/// <param name="AuthorId">Who submitted it.</param>
/// <param name="Counterparts">Who should hear of what the actor did (the author or the assignee), or
/// <see langword="null"/> when it is every handler of requests.</param>
public sealed record TicketFactsDto(Guid Id, int Number, string Subject, Guid AuthorId, IReadOnlyCollection<Guid>? Counterparts);
