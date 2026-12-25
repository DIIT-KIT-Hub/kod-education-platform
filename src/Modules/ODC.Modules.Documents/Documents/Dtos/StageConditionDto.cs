using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A condition of a stage.
/// </summary>
/// <param name="Field">The key of an own field of the type, or <c>$unit</c>, <c>$type</c>, <c>$amount</c>.</param>
/// <param name="Label">The name of the own field; empty for a built-in one, which the client names.</param>
/// <param name="Operator">How it is compared.</param>
/// <param name="Values">What it is compared with: a number with a point, options, identifiers of units or types; none for a flag.</param>
/// <param name="Names">The names of the units or the types, in the order of the values; else none.</param>
public sealed record StageConditionDto(string Field, string Label, StageConditionOperator Operator, IReadOnlyList<string> Values, IReadOnlyList<string> Names)
{
    /// <summary>
    /// Describes conditions.
    /// </summary>
    /// <param name="conditions">The conditions of a stage, if it has any.</param>
    /// <returns>What is shown of them.</returns>
    internal static IReadOnlyList<StageConditionDto> Of(IReadOnlyList<StageCondition>? conditions)
        => [.. (conditions ?? []).Select(Of)];

    /// <summary>
    /// Describes one condition.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <returns>What is shown of it.</returns>
    internal static StageConditionDto Of(StageCondition condition) => new(condition.Field, condition.Label, condition.Operator, condition.Values, condition.Names);
}
