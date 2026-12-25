using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// A stage of a route opened in the editor.
/// </summary>
/// <param name="Participants">The people of the stage in the author's order.</param>
/// <param name="DaysLimit">How many calendar days they have, if the stage has a deadline.</param>
/// <param name="Conditions">The conditions of the stage, a stage skipped at the last sending among them; none for a stage that is always
/// on the route.</param>
public sealed record RouteStageEditDto(IReadOnlyList<RouteParticipantEditDto> Participants, int? DaysLimit, IReadOnlyList<StageConditionDto> Conditions);
