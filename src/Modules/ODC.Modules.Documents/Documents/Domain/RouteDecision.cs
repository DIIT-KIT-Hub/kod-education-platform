namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A route with the conditions of its stages decided (<see cref="StageConditions.Decide"/>).
/// </summary>
/// <param name="Included">The stages the document goes along.</param>
/// <param name="Conditional">Every stage with conditions, the skipped ones whole.</param>
internal sealed record RouteDecision(IReadOnlyList<RouteStage> Included, IReadOnlyList<ConditionalStage> Conditional)
{
    /// <summary>
    /// Gets everybody the route asks.
    /// </summary>
    public IEnumerable<RouteParticipant> Participants => Included.SelectMany(static s => s.Participants);
}
