using ODC.Modules.Organizations.Backups.Dtos;

namespace ODC.Modules.Organizations.Backups.Queries.GetBackupStatus;

/// <summary>
/// The backups of the platform or of one organization in short.
/// </summary>
/// <param name="OrganizationId">The organization, or <see langword="null"/> for the platform.</param>
/// <param name="Code">The organization's code, or <c>platform</c>.</param>
/// <param name="Name">The organization's name; <see langword="null"/> for the platform.</param>
/// <param name="NeedsAttention">Whether its newest good backup is missing, too old or has a problem, or a later one failed.</param>
/// <param name="NewestGood">Its newest backup that was made.</param>
/// <param name="Newest">Its newest attempt, whatever became of it.</param>
public sealed record BackupTargetDto(Guid? OrganizationId, string Code, string? Name, bool NeedsAttention, BackupRunDto? NewestGood, BackupRunDto? Newest);
