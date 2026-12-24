using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Organizations.Backups.Commands.RequestBackup;

/// <summary>
/// What to back up.
/// </summary>
/// <param name="OrganizationId">The organization; nothing for the platform (the master database and its files).</param>
public sealed record RequestBackupDto([Display(Name = "Організація")] Guid? OrganizationId);
