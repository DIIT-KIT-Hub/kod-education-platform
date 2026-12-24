namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A person an author puts on a stage of a route, and what the route asks of them.
/// </summary>
/// <param name="UserId">The person.</param>
/// <param name="Role">What is asked of them.</param>
public sealed record RouteParticipant(Guid UserId, ParticipantRole Role);
