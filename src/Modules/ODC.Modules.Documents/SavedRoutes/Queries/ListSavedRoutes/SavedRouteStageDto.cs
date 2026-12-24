namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// A stage of a saved route.
/// </summary>
/// <param name="Participants">The people who act at the same time.</param>
public sealed record SavedRouteStageDto(IReadOnlyList<SavedRouteParticipantDto> Participants);
