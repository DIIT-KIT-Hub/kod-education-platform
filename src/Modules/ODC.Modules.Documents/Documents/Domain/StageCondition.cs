namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A condition of a stage: the stage is on the route of a document only when what the document says meets it. It is read by
/// <see cref="StageConditions"/>.
/// </summary>
/// <param name="Field">The key of an own field of the document's type, or one of the built-in ones
/// (<see cref="StageConditions.UnitField"/>, <see cref="StageConditions.TypeField"/>, <see cref="StageConditions.AmountField"/>).</param>
/// <param name="Operator">How it is compared.</param>
/// <param name="Values">What it is compared with: a number with a point, options, or identifiers of units or types; none for a flag.</param>
/// <param name="Label">The name of the own field as the condition was written; empty for a built-in one.</param>
/// <param name="Names">The names of the units or the types as the condition was written, in the order of the values; else none.</param>
public sealed record StageCondition(
    string Field,
    StageConditionOperator Operator,
    IReadOnlyList<string> Values,
    string Label,
    IReadOnlyList<string> Names)
{
    /// <summary>
    /// Whether two conditions are the same, their names included.
    /// </summary>
    /// <param name="other">The other condition.</param>
    /// <returns><see langword="true"/> when nothing differs.</returns>
    public bool Equals(StageCondition? other)
        => other is not null && Matches(other) && Label == other.Label && Names.SequenceEqual(other.Names, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Field, Operator, Values.Count, Label);

    /// <summary>
    /// Whether two conditions ask the same: a field or a unit renamed since is still itself.
    /// </summary>
    /// <param name="other">The other condition.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public bool Matches(StageCondition other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Field == other.Field && Operator == other.Operator && Values.SequenceEqual(other.Values, StringComparer.Ordinal);
    }

    /// <summary>
    /// The condition as the audit trail writes it.
    /// </summary>
    /// <returns>The field, the operator and the values.</returns>
    public override string ToString() => $"{(Label.Length > 0 ? Label : Field)} {Operator} {string.Join(" | ", Names.Count > 0 ? Names : Values)}".TrimEnd();
}
