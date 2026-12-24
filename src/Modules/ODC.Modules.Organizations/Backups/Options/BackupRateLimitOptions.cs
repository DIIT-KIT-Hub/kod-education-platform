using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Organizations.Backups.Options;

/// <summary>
/// The rate limit of the backups an administrator asks for, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class BackupRateLimitOptions
{
    /// <summary>
    /// Gets or sets the backups one person asks for in an hour: each one fills the disk with a copy that nothing deletes by
    /// itself.
    /// </summary>
    [Range(1, 10_000)]
    public int BackupRequests { get; set; } = 10;
}
