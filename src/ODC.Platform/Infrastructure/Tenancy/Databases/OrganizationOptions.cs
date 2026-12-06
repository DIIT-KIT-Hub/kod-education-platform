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
    /// Gets or sets the largest connection pool of one organization's database; its application role gets a connection
    /// limit two higher (applied at every start). Every server of the cabinet keeps a pool per organization: the sum over
    /// the organizations and servers must stay below the PostgreSQL <c>max_connections</c>.
    /// </summary>
    [Range(1, 200)]
    public int MaxPoolSize { get; set; } = 10;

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
}
