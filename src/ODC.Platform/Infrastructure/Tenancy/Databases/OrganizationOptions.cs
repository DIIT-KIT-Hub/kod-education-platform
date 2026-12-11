using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Settings of the organizations' databases (section <c>Organizations</c>).
/// </summary>
public sealed class OrganizationOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Organizations";

    /// <summary>
    /// Gets or sets a value indicating whether every organization's database gets PostgreSQL roles of its own (an owner
    /// for the migrations and an application role without DDL, both with random passwords). The administration account
    /// (<c>ConnectionStrings:Administration</c>, else the master's) then needs <c>CREATEDB</c> and <c>CREATEROLE</c>, never
    /// <c>SUPERUSER</c>. Off: every database is used with the master's credentials (a server where roles cannot be
    /// created).
    /// </summary>
    public bool SeparateRoles { get; set; } = true;

    /// <summary>
    /// Gets or sets how many organizations' databases are migrated at once at the start.
    /// </summary>
    [Range(1, 64)]
    public int MigrationParallelism { get; set; } = 4;

    /// <summary>
    /// Gets or sets the largest connection pool of one organization's database on one server; its application role gets
    /// a connection limit of the pools of every server (<see cref="Servers"/>) and two more (applied at every start). The
    /// sum over the organizations and servers must stay below the PostgreSQL <c>max_connections</c>.
    /// </summary>
    [Range(1, 200)]
    public int MaxPoolSize { get; set; } = 10;

    /// <summary>
    /// Gets or sets how many servers of the cabinet share the databases (behind a load balancer): the application role
    /// of an organization admits the pools of all of them.
    /// </summary>
    [Range(1, 64)]
    public int Servers { get; set; } = 1;

    /// <summary>
    /// Gets or sets how long one command of a migration may run, in seconds (a migration that rewrites a large table
    /// takes longer than the usual 30 seconds; the master database's migrations and the commands of the administration
    /// account — creating, dropping and renaming databases — use the same limit).
    /// </summary>
    [Range(30, 86400)]
    public int MigrationTimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Gets or sets the folder of <c>pg_dump</c> and <c>pg_restore</c> (empty: the system path).
    /// </summary>
    public string PostgresTools { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets where backups are written (relative to the content root).
    /// </summary>
    public string BackupRoot { get; set; } = "App_Data/backups";

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="BackupRoot"/> is storage every server of the cabinet shares (a
    /// network share, a mounted volume). With several servers (<see cref="Servers"/> above 1) it must be: the operator's
    /// audit archives of an organization are written where the command ran, and the deletion of the organization encrypts
    /// them again with the platform's key only where it runs — an archive on another server's own disk would stay
    /// encrypted with a key that is gone (review R5-V04). The start warns while several servers do not say so.
    /// </summary>
    public bool BackupRootShared { get; set; }

    /// <summary>
    /// Gets a value indicating whether the backup folder may hold archives the other servers cannot see: several servers
    /// whose <see cref="BackupRoot"/> is not marked as shared.
    /// </summary>
    /// <returns><see langword="true"/> when the start should warn.</returns>
    public bool IsBackupRootUnshared() => Servers > 1 && !BackupRootShared;

    /// <summary>
    /// Gets the connection limit of an organization's application role: the pools of every server and two more.
    /// </summary>
    /// <returns>The limit.</returns>
    public int AppConnectionLimit() => (MaxPoolSize * Servers) + 2;
}
