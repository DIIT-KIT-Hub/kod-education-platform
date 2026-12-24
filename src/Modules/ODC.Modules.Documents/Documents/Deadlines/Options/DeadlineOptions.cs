using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Deadlines.Options;

/// <summary>
/// When the participants of a route are reminded of their deadlines (section <c>Documents:Deadlines</c>).
/// </summary>
public sealed class DeadlineOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Deadlines";

    /// <summary>
    /// Gets or sets how many days before the deadline a participant is reminded of it for the first time (0: only on the
    /// last day itself).
    /// </summary>
    [Range(0, 30)]
    public int RemindBeforeDays { get; set; } = 1;

    /// <summary>
    /// Gets or sets how many times, once a day, a participant and the author are told of a deadline that has passed (0:
    /// never).
    /// </summary>
    [Range(0, 30)]
    public int MaxOverdueNotices { get; set; } = 5;

    /// <summary>
    /// Gets or sets the hour of the day (Kyiv time) before which nobody is reminded.
    /// </summary>
    [Range(0, 23)]
    public int NotBeforeHour { get; set; } = 8;

    /// <summary>
    /// Gets or sets how often the server looks for deadlines to remind of.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "06:00:00")]
    public TimeSpan Period { get; set; } = TimeSpan.FromMinutes(15);
}
