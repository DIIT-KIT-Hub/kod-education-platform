using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A condition the document did not meet.
/// </summary>
/// <param name="Condition">The condition.</param>
/// <param name="Seen">What the document said: a number with a point, an option, <c>true</c> or <c>false</c>, the name of its unit or type.</param>
public sealed record SkipReasonDto(StageConditionDto Condition, string Seen);
