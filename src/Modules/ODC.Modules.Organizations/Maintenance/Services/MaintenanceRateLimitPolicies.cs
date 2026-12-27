using ODC.Modules.Organizations.Maintenance.Options;

namespace ODC.Modules.Organizations.Maintenance.Services;

/// <summary>
/// The names of the rate limit policies of the maintenance.
/// </summary>
internal static class MaintenanceRateLimitPolicies
{
    /// <summary>
    /// A person makes at most <see cref="MaintenanceRateLimitOptions.MaintenanceChanges"/> changes of the maintenance an
    /// hour.
    /// </summary>
    public const string MaintenanceChanges = "maintenance-changes";
}
