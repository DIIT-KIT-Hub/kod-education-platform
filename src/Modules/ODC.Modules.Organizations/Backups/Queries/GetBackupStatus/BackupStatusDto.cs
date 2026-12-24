namespace ODC.Modules.Organizations.Backups.Queries.GetBackupStatus;

/// <summary>
/// Whether the cabinet can be brought back: the newest backups of the platform and of every organization.
/// </summary>
/// <param name="ScheduleEnabled">Whether the cabinet backs itself up every day.</param>
/// <param name="ScheduleHour">At what hour, Kyiv time.</param>
/// <param name="WarnAfterHours">How old, in hours, the newest good backup may be.</param>
/// <param name="Targets">The platform first, then the organizations by their code.</param>
public sealed record BackupStatusDto(bool ScheduleEnabled, int ScheduleHour, int WarnAfterHours, IReadOnlyList<BackupTargetDto> Targets);
