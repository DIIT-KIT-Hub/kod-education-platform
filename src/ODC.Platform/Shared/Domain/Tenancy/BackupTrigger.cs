namespace ODC.Platform.Shared.Domain.Tenancy;

/// <summary>
/// Who began a backup.
/// </summary>
public enum BackupTrigger
{
    /// <summary>The schedule (<c>Organizations:Backups:Schedule</c>).</summary>
    Scheduled,

    /// <summary>The operator's command <c>backup</c>.</summary>
    Operator,

    /// <summary>A platform administrator, on the page of the backups.</summary>
    Administrator,
}
