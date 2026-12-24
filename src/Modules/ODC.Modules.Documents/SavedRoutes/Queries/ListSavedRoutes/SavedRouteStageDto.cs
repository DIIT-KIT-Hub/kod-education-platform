namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// A stage of a saved route.
/// </summary>
/// <param name="Participants">The people who act at the same time.</param>
/// <param name="DaysLimit">How many calendar days they have, if the stage has a deadline.</param>
public sealed record SavedRouteStageDto(IReadOnlyList<SavedRouteParticipantDto> Participants, int? DaysLimit);
