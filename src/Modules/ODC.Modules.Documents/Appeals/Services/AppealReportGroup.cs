using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Appeals that are alike in everything a report counts by.
/// </summary>
/// <param name="Kind">What they are.</param>
/// <param name="Way">How they came.</param>
/// <param name="Outcome">What came of them.</param>
/// <param name="TopicId">The topic.</param>
/// <param name="UnitId">The unit that answers them.</param>
/// <param name="IsCollective">Whether several people signed each.</param>
/// <param name="IsRepeated">Whether they are repeated.</param>
/// <param name="IsConsidered">Whether they are considered: anonymous ones and those set aside are not.</param>
/// <param name="IsFulfilled">Whether they are answered, sent on or returned.</param>
/// <param name="IsInTime">Whether that was in time.</param>
/// <param name="IsPastDue">Whether their deadline passed.</param>
/// <param name="Count">How many they are.</param>
internal sealed record AppealReportGroup(
    AppealKind Kind,
    AppealWay Way,
    AppealOutcome? Outcome,
    Guid? TopicId,
    Guid UnitId,
    bool IsCollective,
    bool IsRepeated,
    bool IsConsidered,
    bool IsFulfilled,
    bool IsInTime,
    bool IsPastDue,
    int Count);
