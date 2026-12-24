namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// A stage of a route opened in the editor.
/// </summary>
/// <param name="Participants">The people of the stage in the author's order.</param>
public sealed record RouteStageEditDto(IReadOnlyList<RouteParticipantEditDto> Participants);
