namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// The conditional stages of the route: they come from a base route, and which of them the document goes along is decided as it
/// is sent (<see cref="StageConditions"/>). The route of a sent document holds only the stages it goes along.
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// Whether the conditions of the route as it is were decided in this change: a document is never sent otherwise.
    /// </summary>
    private bool _conditionsDecided;

    /// <summary>
    /// Gets the stages of the route that have conditions; those skipped at the last sending are kept whole here.
    /// </summary>
    public IReadOnlyList<ConditionalStage> ConditionalStages { get; private set; } = [];

    /// <summary>
    /// The whole route as its author wrote it, the skipped stages in their places.
    /// </summary>
    /// <returns>The stages.</returns>
    internal IReadOnlyList<RouteStage> WholeRoute() => StageConditions.Unfold(RouteSteps(), ConditionalStages);

    /// <summary>
    /// Leaves the stages on the route whose conditions the document meets, right before it is sent.
    /// </summary>
    /// <param name="decision">The decision on the whole route (<see cref="WholeRoute"/>).</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>The removed signatures: the caller keeps them with <see cref="Annul"/>.</returns>
    internal IReadOnlyList<DocumentSignature> Decide(RouteDecision decision, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(decision);
        EnsureEditable();
        var steps = RouteRules.Lay(decision.Included);
        var removed = RouteSteps().SequenceEqual(steps) ? [] : ChangeRoute(steps, _ => moment, moment);
        SetConditionalStages(decision.Conditional);
        _conditionsDecided = true;
        return removed;
    }

    /// <summary>
    /// Keeps the conditional stages of a changed route.
    /// </summary>
    /// <param name="stages">The stages.</param>
    private void SetConditionalStages(IReadOnlyList<ConditionalStage> stages)
    {
        _conditionsDecided = false;
        if (!ConditionalStages.SequenceEqual(stages))
        {
            ConditionalStages = stages;
        }
    }

    /// <summary>
    /// Throws when nobody decided which stages the document goes along: it would be sent to people it must not reach.
    /// </summary>
    private void EnsureConditionsDecided()
    {
        if (ConditionalStages.Count > 0 && !_conditionsDecided)
        {
            throw new InvalidOperationException("The conditions of the route were not decided before the document was sent.");
        }

        _conditionsDecided = false;
    }
}
