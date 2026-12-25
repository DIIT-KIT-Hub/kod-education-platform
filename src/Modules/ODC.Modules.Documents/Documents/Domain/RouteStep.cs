namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A participant's place on a route (<see cref="RouteRules.Lay"/>).
/// </summary>
/// <param name="UserId">The person; empty for a step addressed to a position or a group.</param>
/// <param name="Role">What is asked of them.</param>
/// <param name="Stage">The 1-based stage.</param>
/// <param name="Order">The 1-based position on the whole route.</param>
/// <param name="DaysLimit">The limit of the stage in calendar days (<see cref="RouteStage.DaysLimit"/>).</param>
/// <param name="Address">The position or the group, or <see langword="null"/> for a person.</param>
/// <param name="Invitee">The person without an account, or <see langword="null"/> for anybody else.</param>
internal sealed record RouteStep(Guid UserId, ParticipantRole Role, int Stage, int Order, int? DaysLimit = null, RouteAddress? Address = null, Invitee? Invitee = null);
