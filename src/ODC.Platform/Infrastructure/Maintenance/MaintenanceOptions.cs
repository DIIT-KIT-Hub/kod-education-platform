using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// The settings of the cabinet's maintenance (<c>Maintenance:*</c>; ADR 0011).
/// </summary>
public sealed class MaintenanceOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Maintenance";

    /// <summary>
    /// Gets or sets how often a process reads the open window again, in seconds: the round that catches a lost signal and
    /// a change the operator's command made.
    /// </summary>
    [Range(5, 60)]
    public int RefreshSeconds { get; set; } = 15;

    /// <summary>
    /// Gets or sets the longest window from its planned start to its planned end, in hours: a stolen sign-in of an
    /// administrator cannot close the cabinet for longer in one change.
    /// </summary>
    [Range(1, 720)]
    public int LongestWindowHours { get; set; } = 72;

    /// <summary>
    /// Gets or sets how far ahead a window may be planned, in days.
    /// </summary>
    [Range(1, 365)]
    public int LongestNoticeDays { get; set; } = 90;

    /// <summary>
    /// Gets or sets the longest random pause of a background service before its first round after a maintenance, in
    /// seconds: the paused work does not resume all at once.
    /// </summary>
    [Range(0, 600)]
    public int ResumeSpreadSeconds { get; set; } = 120;

    /// <summary>
    /// Gets the refresh interval.
    /// </summary>
    public TimeSpan Refresh => TimeSpan.FromSeconds(RefreshSeconds);

    /// <summary>
    /// Gets the longest window.
    /// </summary>
    public TimeSpan LongestWindow => TimeSpan.FromHours(LongestWindowHours);

    /// <summary>
    /// Gets how far ahead a window may be planned.
    /// </summary>
    public TimeSpan LongestNotice => TimeSpan.FromDays(LongestNoticeDays);
}
