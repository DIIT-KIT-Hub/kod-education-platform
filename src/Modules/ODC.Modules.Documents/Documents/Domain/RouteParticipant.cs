namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Whom an author puts on a stage of a route — a person, a position or a group —, and what the route asks of them.
/// </summary>
/// <param name="UserId">The person; empty when the place is addressed to a position or a group.</param>
/// <param name="Role">What is asked of them.</param>
/// <param name="Address">The position or the group, or <see langword="null"/> for a person.</param>
public sealed record RouteParticipant(Guid UserId, ParticipantRole Role, RouteAddress? Address = null);
