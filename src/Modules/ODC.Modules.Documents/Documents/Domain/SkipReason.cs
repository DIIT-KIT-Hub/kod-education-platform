namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A condition a document did not meet as it was sent.
/// </summary>
/// <param name="Condition">The condition.</param>
/// <param name="Seen">What the document said: a number with a point, an option, <c>true</c> or <c>false</c>, the name of its unit or
/// of its type.</param>
public sealed record SkipReason(StageCondition Condition, string Seen);
