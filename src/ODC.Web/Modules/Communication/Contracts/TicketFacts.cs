namespace ODC.Web.Modules.Communication.Contracts;

/// <summary>
/// A request to the platform support, as a notification tells about it.
/// </summary>
/// <param name="Id">The request.</param>
/// <param name="Number">Its number.</param>
/// <param name="Subject">Its subject.</param>
/// <param name="Counterparts">Who should hear of what the actor did (the author or the assignee), or
/// <see langword="null"/> when it is every handler of requests.</param>
public sealed record TicketFacts(Guid Id, int Number, string Subject, IReadOnlyCollection<Guid>? Counterparts);
