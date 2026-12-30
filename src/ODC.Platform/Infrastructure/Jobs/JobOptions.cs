using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Settings of the exports and imports done in the background (section <c>Jobs</c>).
/// </summary>
public sealed class JobOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Jobs";

    /// <summary>
    /// Gets or sets how many short exports and imports a worker does at once: one consumer looks for exports first, the others
    /// for imports first. A long export is made beside them, one at a time.
    /// </summary>
    [Range(1, 16)]
    public int Concurrency { get; set; } = 3;

    /// <summary>
    /// Gets or sets how often a worker that gets no signals (no broker) looks for ordered jobs; one that gets them, and a
    /// process that does everything itself, looks once a minute.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:02", "00:10:00")]
    public TimeSpan Period { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets how long one attempt may last.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan MaxDuration { get; set; } = TimeSpan.FromHours(2);

    /// <summary>
    /// Gets or sets how long a job lasts before its owner is notified of its end; the page that waits for a quicker one
    /// shows it anyway.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "01:00:00")]
    public TimeSpan NoticeAfter { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets how many hours a prepared file, or the report of a saved import, is kept.
    /// </summary>
    [Range(1, 720)]
    public int ResultHours { get; set; } = 72;

    /// <summary>
    /// Gets or sets how many hours a checked file waits for the confirmation of its import.
    /// </summary>
    [Range(1, 168)]
    public int SourceHours { get; set; } = 24;

    /// <summary>
    /// Gets or sets how many days the row of an ended job is kept.
    /// </summary>
    [Range(1, 365)]
    public int RetentionDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many unfinished jobs one person may have in an organization.
    /// </summary>
    [Range(1, 50)]
    public int UnfinishedPerPerson { get; set; } = 10;

    /// <summary>
    /// Gets or sets how many unfinished jobs an organization may have.
    /// </summary>
    [Range(1, 1000)]
    public int UnfinishedPerOrganization { get; set; } = 200;

    /// <summary>
    /// Gets or sets the largest prepared file in megabytes. A list has no limit of rows: this one only keeps a single file
    /// from taking the whole storage.
    /// </summary>
    [Range(1, 102_400)]
    public int MaxResultMegabytes { get; set; } = 10_240;
}
