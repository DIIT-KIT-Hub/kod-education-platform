namespace ODC.Modules.Documents.Appeals.Queries.GetAppealDeadline;

/// <summary>
/// The deadline an appeal would have.
/// </summary>
/// <param name="DueOn">The Kyiv day.</param>
/// <param name="DueAt">The moment.</param>
/// <param name="RedirectBy">The last Kyiv day it may be sent on to another body.</param>
public sealed record AppealDeadlineDto(DateOnly DueOn, DateTimeOffset DueAt, DateOnly RedirectBy);
