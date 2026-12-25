namespace ODC.Modules.Documents.Resolutions.Queries.GetResolutionDueDay;

/// <summary>
/// The last day a number of working days gives.
/// </summary>
/// <param name="Day">The day, in Kyiv time.</param>
public sealed record ResolutionDueDayDto(DateOnly Day);
