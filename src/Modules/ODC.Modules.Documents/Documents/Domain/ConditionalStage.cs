namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A stage of a route that has conditions. A stage the route holds is found by its number; one that was skipped as the document
/// was sent is kept whole here, so the author gets it back when they correct the document.
/// </summary>
/// <param name="Stage">The 1-based number of the stage on the whole route, the skipped stages counted.</param>
/// <param name="Conditions">Its conditions, all of which must be met.</param>
/// <param name="Skipped">What was left out and why, or <see langword="null"/> while the stage is on the route.</param>
public sealed record ConditionalStage(int Stage, IReadOnlyList<StageCondition> Conditions, SkippedStage? Skipped = null)
{
    /// <summary>
    /// Whether two stages are the same, condition by condition.
    /// </summary>
    /// <param name="other">The other stage.</param>
    /// <returns><see langword="true"/> when nothing differs.</returns>
    public bool Equals(ConditionalStage? other)
        => other is not null && Stage == other.Stage && Conditions.SequenceEqual(other.Conditions) && Equals(Skipped, other.Skipped);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Stage, Conditions.Count, Skipped);

    /// <summary>
    /// The stage as the audit trail writes it.
    /// </summary>
    /// <returns>The number and the conditions.</returns>
    public override string ToString() => $"{Stage}{(Skipped is null ? string.Empty : " (skipped)")}: {string.Join("; ", Conditions)}";
}
