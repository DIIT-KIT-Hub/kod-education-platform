using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// The daily backups (section <c>Organizations:Backups:Schedule</c>).
/// </summary>
public sealed class BackupScheduleOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether the cabinet backs itself up every day.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the hour of the day, Kyiv time.
    /// </summary>
    [Range(0, 23)]
    public int Hour { get; set; } = 2;

    /// <summary>
    /// Gets or sets of how many last days with a backup the newest one is kept.
    /// </summary>
    [Range(1, 365)]
    public int KeepDaily { get; set; } = 7;

    /// <summary>
    /// Gets or sets of how many last weeks with a backup the newest one is kept.
    /// </summary>
    [Range(0, 260)]
    public int KeepWeekly { get; set; } = 4;

    /// <summary>
    /// Gets or sets of how many last months with a backup the newest one is kept.
    /// </summary>
    [Range(0, 120)]
    public int KeepMonthly { get; set; } = 6;

    /// <summary>
    /// Gets or sets a value indicating whether every backup the server makes is read back whole.
    /// </summary>
    public bool VerifyAfter { get; set; } = true;
}
