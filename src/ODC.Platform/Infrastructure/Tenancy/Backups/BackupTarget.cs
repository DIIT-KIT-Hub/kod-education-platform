using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// What is backed up.
/// </summary>
/// <param name="OrganizationId">The organization, or <see langword="null"/> for the platform.</param>
/// <param name="Code">The organization's code, or <c>platform</c>.</param>
public sealed record BackupTarget(Guid? OrganizationId, string Code)
{
    /// <summary>
    /// Gets the platform: the master database and its files.
    /// </summary>
    public static BackupTarget Platform { get; } = new(null, AuditArchives.PlatformTrail);
}
