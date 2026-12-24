using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// The backups of the platform or of one organization in short.
/// </summary>
/// <param name="Target">What is backed up.</param>
/// <param name="Name">The organization's name; <see langword="null"/> for the platform.</param>
/// <param name="NewestGood">The newest backup that was made.</param>
/// <param name="Newest">The newest attempt, whatever became of it.</param>
/// <param name="NeedsAttention">Whether the newest good backup is missing, too old or has a problem, or a later one failed.</param>
public sealed record BackupStatus(BackupTarget Target, string? Name, BackupRun? NewestGood, BackupRun? Newest, bool NeedsAttention);
