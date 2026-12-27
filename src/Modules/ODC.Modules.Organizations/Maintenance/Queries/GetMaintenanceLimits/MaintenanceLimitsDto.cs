namespace ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceLimits;

/// <summary>
/// What the settings allow of a maintenance (<c>Maintenance:*</c>).
/// </summary>
/// <param name="LongestWindowHours">The longest window from its planned start to its planned end, in hours.</param>
/// <param name="LongestNoticeDays">How far ahead a window may be planned, in days.</param>
public sealed record MaintenanceLimitsDto(int LongestWindowHours, int LongestNoticeDays);
