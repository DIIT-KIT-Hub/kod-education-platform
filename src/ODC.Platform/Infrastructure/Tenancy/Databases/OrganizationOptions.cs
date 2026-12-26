using System.ComponentModel.DataAnnotations;
using ODC.Platform.Modules;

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
    /// <c>SUPERUSER</c>. Off: every database is created, owned, migrated and used by the master's owner (a server where
    /// roles cannot be created), so the settings check refuses it with <c>Database:SeparateRole</c> on or with
    /// <c>ConnectionStrings:Administration</c> (a database that account created would be its own, and the master's owner
    /// could not migrate it), and every start warns (review R2-X03, <see cref="SharedRolesReason"/>).
    /// </summary>
    public bool SeparateRoles { get; set; } = true;

    /// <summary>
    /// Gets the names of the databases whose organization has no roles of its own although
    /// <see cref="SeparateRoles"/> is on: those created while it was off, which run as the master's owner. Only a database
    /// named here does (audit DB-01): for any other one, passwords missing from the registry are an error — a row somebody
    /// emptied —, never a reason to serve its requests as the owner.
    /// </summary>
    public IList<string> DatabasesWithoutRoles { get; } = [];

    /// <summary>
    /// Gets or sets how many days pass between the decision to delete an organization and the deletion (0–90; 0: at
    /// once). Until then its database, roles, files and key stay whole and a platform administrator can cancel the
    /// deletion or carry it out at once.
    /// </summary>
    [Range(0, 90)]
    public int DeletionGraceDays { get; set; } = 7;

    /// <summary>
    /// Gets or sets how many organizations' databases are migrated at once at the start.
    /// </summary>
    [Range(1, 64)]
    public int MigrationParallelism { get; set; } = 4;

    /// <summary>
    /// Gets or sets the largest connection pool of one organization's database on one server; its application role gets
    /// a connection limit of the pools of every process (<see cref="ProcessCount"/>) and of one operator command, and two more
    /// (<see cref="AppConnectionLimit"/>, applied at every start). The
    /// sum over the organizations and processes must stay below the PostgreSQL <c>max_connections</c>.
    /// </summary>
    [Range(1, 200)]
    public int MaxPoolSize { get; set; } = 10;

    /// <summary>
    /// Gets or sets how many servers answer the requests of the cabinet (behind a load balancer): each enforces its share of
    /// the limits over time (<c>RateLimitShare</c>). A worker answers none and is not counted here but in
    /// <see cref="Processes"/>; the authentication servers are counted in <see cref="AuthServers"/>.
    /// </summary>
    [Range(1, 64)]
    public int Servers { get; set; } = 1;

    /// <summary>
    /// Gets or sets how many authentication servers (<c>Hosting:Role=Auth</c>) sign people in and issue the tokens. Empty
    /// while every server does it itself (<c>Hosting:Role=All</c>). Like <see cref="Servers"/>, every process is given the
    /// same number.
    /// </summary>
    [Range(1, 64)]
    public int? AuthServers { get; set; }

    /// <summary>
    /// Gets or sets how many processes of the cabinet open the databases at once: every server, every
    /// authentication server and every worker (<c>Hosting:Role</c>). Without it as many as there are <see cref="Servers"/>, each doing everything. The connection
    /// limits of the PostgreSQL roles follow it, so every process is given the same number.
    /// </summary>
    [Range(1, 128)]
    public int? Processes { get; set; }

    /// <summary>
    /// Gets or sets how long one command of a migration may run, in seconds (a migration that rewrites a large table
    /// takes longer than the usual 30 seconds; the master database's migrations and the commands of the administration
    /// account — creating, dropping and renaming databases — use the same limit).
    /// </summary>
    [Range(30, 86400)]
    public int MigrationTimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Gets or sets how long the start (and the operator's <c>migrate</c>) waits for the lifecycle lock of one organization
    /// another operation holds — an operator's backup of an hour, a restore, a deletion — in seconds (review R4-Y04 =
    /// R5-Y03). The start no longer waits for ever: an organization whose lock it did not get in time is left out with a
    /// warning, stays unavailable (503 <c>organization_unavailable</c>) and is prepared by the background work as soon as
    /// the lock is free (<c>DeferredOrganizationsService</c>, every 30 s); <c>migrate</c> names it and exits 1.
    /// </summary>
    [Range(0, 3600)]
    public int StartLockWaitSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets the folder of <c>pg_dump</c> and <c>pg_restore</c> (empty: the system path).
    /// </summary>
    public string PostgresTools { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets where backups are written (relative to the content root).
    /// </summary>
    public string BackupRoot { get; set; } = "App_Data/backups";

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="BackupRoot"/> is storage every process of the cabinet shares (a
    /// network share, a mounted volume). With several of them (<see cref="ProcessCount"/> above 1) it must be: the operator's
    /// audit archives of an organization are written where the command ran, and the deletion of the organization encrypts
    /// them again with the platform's key only where it runs — an archive on another server's own disk would stay
    /// encrypted with a key that is gone (review R5-V04). The start warns while several processes do not say so.
    /// </summary>
    public bool BackupRootShared { get; set; }

    /// <summary>
    /// Gets how many processes open the databases: <see cref="Processes"/>, else as many as there are <see cref="Servers"/>.
    /// </summary>
    /// <returns>The number.</returns>
    public int ProcessCount() => Processes ?? Servers;

    /// <summary>
    /// Gets how many processes sign people in and issue the tokens: the <see cref="AuthServers"/>, else every one of the
    /// <see cref="Servers"/>.
    /// </summary>
    /// <returns>The number.</returns>
    public int Issuers() => AuthServers ?? Servers;

    /// <summary>
    /// Gets how many processes answer the same requests as one of a role, itself included: what a limit over time is
    /// divided by.
    /// </summary>
    /// <param name="role">The role of the process.</param>
    /// <returns>The number.</returns>
    public int Peers(IProcessRole role)
    {
        ArgumentNullException.ThrowIfNull(role);
        return role.Role == ProcessRole.Auth ? Issuers() : Servers;
    }

    /// <summary>
    /// Gets a value indicating whether the backup folder may hold archives the other processes cannot see: several of them
    /// whose <see cref="BackupRoot"/> is not marked as shared.
    /// </summary>
    /// <returns><see langword="true"/> when the start should warn.</returns>
    public bool IsBackupRootUnshared() => ProcessCount() > 1 && !BackupRootShared;

    /// <summary>
    /// Gets the connection limit of an organization's application role (review R5-V09): the pools of every process and of
    /// one operator command (a process with the same pools: <c>outbox</c> in that organization; a limit is a ceiling, so
    /// it admits the whole pool) and two more (the start's check that the role signs in with its password, and one to
    /// spare).
    /// </summary>
    /// <returns>The limit.</returns>
    public int AppConnectionLimit() => (MaxPoolSize * (ProcessCount() + 1)) + 2;

    /// <summary>
    /// Why organizations' databases are served without roles of their own (review R2-X03), for the warning of every
    /// start: their requests and migrations then run as the master's owner (<c>ConnectionStrings:Database</c>), so a
    /// compromised request path of one organization reaches every database, the master's tables and the platform's trail.
    /// </summary>
    /// <param name="withoutRoles">The organizations whose database has no roles of its own (created while
    /// <see cref="SeparateRoles"/> was off: a repair never gives them roles).</param>
    /// <returns>The reason, or null when every database has roles of its own.</returns>
    public string? SharedRolesReason(int withoutRoles)
    {
        if (!SeparateRoles)
        {
            return "Organizations:SeparateRoles is false";
        }

        return withoutRoles > 0
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{withoutRoles} organizations were created while Organizations:SeparateRoles was false")
            : null;
    }
}
