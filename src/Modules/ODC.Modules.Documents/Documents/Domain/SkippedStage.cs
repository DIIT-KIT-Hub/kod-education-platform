namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A stage that was left out of a route as the document was sent.
/// </summary>
/// <param name="Places">Whom it would have asked.</param>
/// <param name="DaysLimit">Its limit in calendar days (<see cref="RouteStage.DaysLimit"/>).</param>
/// <param name="Reasons">The conditions the document did not meet.</param>
public sealed record SkippedStage(IReadOnlyList<SkippedPlace> Places, int? DaysLimit, IReadOnlyList<SkipReason> Reasons)
{
    /// <summary>
    /// Whether two stages are the same, place by place.
    /// </summary>
    /// <param name="other">The other stage.</param>
    /// <returns><see langword="true"/> when nothing differs.</returns>
    public bool Equals(SkippedStage? other)
        => other is not null && DaysLimit == other.DaysLimit && Places.SequenceEqual(other.Places) && Reasons.SequenceEqual(other.Reasons);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Places.Count, DaysLimit, Reasons.Count);
}
