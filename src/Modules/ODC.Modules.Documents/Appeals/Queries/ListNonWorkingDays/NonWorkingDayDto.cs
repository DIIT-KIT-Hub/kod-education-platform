namespace ODC.Modules.Documents.Appeals.Queries.ListNonWorkingDays;

/// <summary>
/// A day nobody works besides the weekends.
/// </summary>
/// <param name="Id">The row of the calendar.</param>
/// <param name="Day">The day.</param>
/// <param name="Name">Why nobody works.</param>
public sealed record NonWorkingDayDto(Guid Id, DateOnly Day, string Name);
