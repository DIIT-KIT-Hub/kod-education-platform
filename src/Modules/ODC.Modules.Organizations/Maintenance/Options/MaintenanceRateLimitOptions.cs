using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Organizations.Maintenance.Options;

/// <summary>
/// The rate limit of what an administrator does with the maintenance, in the section every rate limit shares
/// (<c>RateLimits</c>).
/// </summary>
public sealed class MaintenanceRateLimitOptions
{
    /// <summary>
    /// Gets or sets how often one person plans, changes or ends a maintenance or begins to work during one, in an hour: each
    /// change is told to every open page and e-mailed to the administrators.
    /// </summary>
    [Range(1, 10_000)]
    public int MaintenanceChanges { get; set; } = 30;
}
