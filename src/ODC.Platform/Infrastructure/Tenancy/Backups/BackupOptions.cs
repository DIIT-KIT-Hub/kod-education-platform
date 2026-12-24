using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// The backups the cabinet makes itself and what it says about them (section <c>Organizations:Backups</c>). Where they are
/// written is <c>Organizations:BackupRoot</c>.
/// </summary>
public sealed class BackupOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Organizations:Backups";

    /// <summary>
    /// Gets or sets how old, in hours, the newest good backup may be before the administrator and the readiness are told: a
    /// day and the time a backup takes, with some to spare.
    /// </summary>
    [Range(1, 8760)]
    public int WarnAfterHours { get; set; } = 36;

    /// <summary>
    /// Gets or sets the schedule.
    /// </summary>
    [ValidateObjectMembers]
    public BackupScheduleOptions Schedule { get; set; } = new();
}
