namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A stage of a route as its author writes it: its participants act in parallel, and the next stage opens once everyone
/// who has something to do on this one did it.
/// </summary>
/// <param name="Participants">The people of the stage.</param>
/// <param name="DaysLimit">How many calendar days the participants have from the moment the stage opens, or
/// <see langword="null"/> without a deadline.</param>
/// <param name="Conditions">What a document must say for the stage to be on its route (<see cref="StageConditions"/>), or
/// <see langword="null"/> for a stage that always is.</param>
public sealed record RouteStage(IReadOnlyList<RouteParticipant> Participants, int? DaysLimit = null, IReadOnlyList<StageCondition>? Conditions = null);
