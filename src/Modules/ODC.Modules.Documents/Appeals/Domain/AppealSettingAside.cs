namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// The decision not to consider an appeal.
/// </summary>
/// <param name="Reason">Why.</param>
/// <param name="DecidedBy">The head who decided it.</param>
/// <param name="DecidedOn">The day of the decision.</param>
/// <param name="InformedOn">The day the applicant was told.</param>
/// <param name="Explanation">What they were told.</param>
/// <param name="PreviousAppealId">The answered appeal a repeated one repeats.</param>
public sealed record AppealSettingAside(AppealSetAsideReason Reason, string DecidedBy, DateOnly DecidedOn, DateOnly InformedOn, string Explanation, Guid? PreviousAppealId = null);
