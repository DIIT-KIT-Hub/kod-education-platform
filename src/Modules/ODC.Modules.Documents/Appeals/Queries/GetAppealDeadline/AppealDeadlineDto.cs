namespace ODC.Modules.Documents.Appeals.Queries.GetAppealDeadline;

/// <summary>
/// The deadlines an appeal would have.
/// </summary>
/// <param name="DueOn">The Kyiv day.</param>
/// <param name="DueAt">The moment.</param>
/// <param name="LastWorkingDay">The last working day before the deadline, when nobody works on its day.</param>
/// <param name="RedirectBy">The last Kyiv day it is sent on to another body in time.</param>
/// <param name="ReturnImproperBy">The last Kyiv day an improperly drawn up one is returned in time; nothing for a request.</param>
/// <param name="ReturnIncompleteBy">The last Kyiv day one that lacks data is returned in time; nothing for a request.</param>
/// <param name="ExtensionNoticeBy">The last Kyiv day to tell of an extension of a request; nothing for an appeal and an urgent one.</param>
public sealed record AppealDeadlineDto(
    DateOnly DueOn,
    DateTimeOffset DueAt,
    DateOnly? LastWorkingDay,
    DateOnly RedirectBy,
    DateOnly? ReturnImproperBy,
    DateOnly? ReturnIncompleteBy,
    DateOnly? ExtensionNoticeBy);
