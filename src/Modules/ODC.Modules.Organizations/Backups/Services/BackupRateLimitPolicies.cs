using ODC.Modules.Organizations.Backups.Options;

namespace ODC.Modules.Organizations.Backups.Services;

/// <summary>
/// The names of the rate limit policies of the backups.
/// </summary>
internal static class BackupRateLimitPolicies
{
    /// <summary>
    /// A person asks for at most <see cref="BackupRateLimitOptions.BackupRequests"/> backups an hour.
    /// </summary>
    public const string BackupRequests = "backup-requests";
}
