using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): creates and removes whole organization folders

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// The life of an organization (OWASP: tenant onboarding and offboarding): creation (the registry row in the state
/// <see cref="OrganizationState.Creating"/> with new secrets and the administrator's choice of the root unit, then in
/// the background the roles, the database, the migrations, the root unit, each step recorded, then
/// <see cref="OrganizationState.Active"/>), suspension, resumption, rotation of the passwords and deletion (the
/// database, its roles, its files and its key). A failed creation removes what was created and is audited; every step
/// can run again, so the background work (<see cref="OrganizationCreationService"/>, at every start too) finishes an
/// interrupted creation, and a start an interrupted deletion. Every change of an organization's life — and its backup and
/// restore — runs under the organization's lifecycle lock (<see cref="MasterLocks.LifecycleOf"/>, review R5-08) and reads
/// the organization again under it: a request waits for it at most <see cref="RequestWait"/> and is then told the
/// organization is busy (409 <c>organization_busy</c>), the operator's commands and the start wait until it is free.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="databases">Where the databases of organizations are.</param>
/// <param name="masterDatabase">Saves as the master's owner what its application role may not write.</param>
/// <param name="admin">Creates and drops databases and roles.</param>
/// <param name="secrets">Encrypts the passwords and seals the decisions to delete.</param>
/// <param name="keys">The keys of the files.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="memberships">Brings the memberships in line with the positions (after a resumption).</param>
/// <param name="cache">The access cache.</param>
/// <param name="schema">Which organizations failed their preparation (a resumption clears the mark).</param>
/// <param name="identity">Ends sessions.</param>
/// <param name="storage">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="currentUser">Who asks for a new organization.</param>
/// <param name="queue">Wakes the background work of creations.</param>
/// <param name="audit">Records a creation that failed and the export of a deleted organization's trail.</param>
/// <param name="archives">Keeps the audit trail of a deleted organization.</param>
/// <param name="backups">Backs up and restores organizations.</param>
/// <param name="administrators">The rule that somebody can always administer the platform.</param>
/// <param name="logger">The logger.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="stores">The stores of the files; without them the files are a folder of this machine.</param>
/// <param name="ledger">The record of the erased accounts outside the master (null: a container without one, the master
/// alone says who is erased).</param>
/// <param name="trails">The chains of the audit trails (null: a container without them; the trail of a new organization then
/// begins its chain with its first verification).</param>
public sealed partial class OrganizationProvisioning(
    MasterDbContext master,
    OrganizationDatabases databases,
    MasterDatabase masterDatabase,
    OrganizationDatabaseAdmin admin,
    OrganizationSecrets secrets,
    FileKeys keys,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    Memberships memberships,
    AccessCache cache,
    OrganizationSchema schema,
    IIdentityService identity,
    IOptions<StorageOptions> storage,
    IHostEnvironment environment,
    ICurrentUser currentUser,
    OrganizationCreationQueue queue,
    IAuditLogger audit,
    AuditArchives archives,
    OrganizationBackups backups,
    PlatformAdministrators administrators,
    ILogger<OrganizationProvisioning> logger,
    TimeProvider timeProvider,
    BlobStores? stores = null,
    ErasureLedger? ledger = null,
    AuditTrails? trails = null) : IOrganizationProvisioning
{
    /// <summary>
    /// The most characters of a failure's message the audit entry of a failed creation keeps.
    /// </summary>
    private const int FailureMessageLength = 300;

    /// <summary>
    /// Gets or sets how long a request of the administration waits for the lifecycle lock another operation holds (a
    /// backup, a restore, a rotation, another request) before it answers 409 <c>organization_busy</c>.
    /// </summary>
    public TimeSpan RequestWait { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets how many days pass between the decision to delete an organization and the deletion
    /// (<see cref="OrganizationOptions.DeletionGraceDays"/>; 0: it is deleted at once).
    /// </summary>
    public int DeletionGraceDays => databases.DeletionGraceDays;

    /// <inheritdoc />
    public async Task<Result<Guid>> CreateAsync(string code, string name, string? shortName, Guid typeId, int sortOrder, CancellationToken cancellationToken)
    {
        // The request only registers the organization (review I7.7): creating the database and running its migrations
        // take long, and a client that goes away must not cancel them halfway. The background work does it.
        var registered = await RegisterAsync(code, name, shortName, typeId, sortOrder, currentUser.Id, cancellationToken);
        if (!registered.IsSuccess)
        {
            return registered.Error;
        }

        queue.Signal();
        return registered.Value.Id;
    }

    /// <summary>
    /// Creates an organization at once, in this call (the server's own first organization at a start).
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The name.</param>
    /// <param name="shortName">The abbreviation.</param>
    /// <param name="typeId">The unit type of the root.</param>
    /// <param name="sortOrder">The display order of the root.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization's identifier, or an error.</returns>
    public async Task<Result<Guid>> CreateNowAsync(string code, string name, string? shortName, Guid typeId, int sortOrder, CancellationToken cancellationToken)
    {
        var registered = await RegisterAsync(code, name, shortName, typeId, sortOrder, null, cancellationToken);
        if (!registered.IsSuccess)
        {
            return registered.Error;
        }

        // Under the organization's lifecycle lock, like the background work (which may find the registered row meanwhile).
        var organization = registered.Value;
        await using var connection = await TryLockAsync(MasterLocks.LifecycleOf(organization.Id), Timeout.InfiniteTimeSpan, cancellationToken);
        try
        {
            await CompleteCreationAsync(organization, cancellationToken);
        }
        catch
        {
            await RemoveFailedCreationAsync(organization.Id, connection);
            throw;
        }

        return organization.Id;
    }

    /// <summary>
    /// Finishes the creation of a registered organization unless another server (or the start) works on it: a lock of
    /// that organization is held on a connection of its own for the whole work. A failure removes what was created and
    /// is audited in the platform's trail; a cancellation (the server stopping) leaves it for the next round.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether this call finished the creation.</returns>
    public async Task<bool> FinishCreationAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await TryLockAsync(MasterLocks.LifecycleOf(id), TimeSpan.Zero, cancellationToken);
        if (connection is null)
        {
            return false;
        }

        // Read after the lock: the holder before may have finished or removed it.
        if (await master.Organizations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) is not { State: OrganizationState.Creating } organization)
        {
            return false;
        }

        try
        {
            await CompleteCreationAsync(organization, cancellationToken);
            LogCreated(logger, organization.Code);
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            await FailCreationAsync(organization, exception, connection);
            return false;
        }
    }

    /// <summary>
    /// Finishes the creation of an organization: the roles, the database, the migrations and the root unit, whatever of
    /// them is missing, recording each step, then opens it. The root unit gets the type and order chosen at the
    /// registration (review I8.1).
    /// </summary>
    /// <param name="organization">The organization (tracked by the master context of this scope).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task CompleteCreationAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var typeId = organization.RootTypeId ?? await master.UnitTypes.Where(static t => t.IsOrganization).OrderBy(static t => t.SortOrder).Select(static t => t.Id).FirstAsync(cancellationToken);
        await StepAsync(organization, OrganizationCreationStep.Database, cancellationToken);
        await admin.CreateAsync(organization, cancellationToken);
        await StepAsync(organization, OrganizationCreationStep.Schema, cancellationToken);
        organization.Migrated(await admin.MigrateAsync(organization, cancellationToken), timeProvider.GetUtcNow());
        if (trails is not null)
        {
            // Before the first entry: each one has its link from the save that writes it (review R5-C07).
            await trails.TryBeginAsync(organization, cancellationToken);
        }

        await StepAsync(organization, OrganizationCreationStep.Structure, cancellationToken);
        await scopes.RunAsync(organization, async services =>
        {
            var db = services.GetRequiredService<OrganizationDbContext>();
            if (!await db.OrganizationUnits.AnyAsync(u => u.Id == organization.Id, cancellationToken))
            {
                var root = OrganizationUnit.Root(organization.Id, organization.Code, organization.Name, typeId);
                root.Update(organization.Code, organization.Name, organization.ShortName, typeId, organization.RootSortOrder);
                db.OrganizationUnits.Add(root);
                await db.SaveChangesAsync(cancellationToken);
            }
        });

        organization.Activate();
        await master.SaveChangesAsync(cancellationToken);
        registry.Invalidate();
    }

    /// <inheritdoc />
    public async Task<Result> RenameAsync(Guid id, string code, string name, string? shortName, CancellationToken cancellationToken)
    {
        if (await master.Organizations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) is not { } organization)
        {
            return Result.Success();
        }

        var normalized = Guard.Code(code, OrganizationUnit.CodeMaxLength);
        if (await master.Organizations.AnyAsync(o => o.Id != id && o.Code == normalized, cancellationToken))
        {
            return Error.Conflict(Texts.T("Організація з таким кодом уже існує."));
        }

        // Only a code that changes is held to the rules of a new one: an organization registered under a reserved word
        // before keeps it.
        if (normalized != organization.Code && await RefuseCodeAsync(normalized, id, cancellationToken) is { } refused)
        {
            return refused;
        }

        organization.Rename(code, name, shortName);
        await master.SaveChangesAsync(cancellationToken);
        registry.Invalidate();
        return Result.Success();
    }

    /// <summary>
    /// Suspends an organization: no requests, its database refuses the application role, and people who work only there
    /// are signed out everywhere. Under its lifecycle lock and the lock of the platform's administrators
    /// (<see cref="PlatformAdministrators"/>), so the last active organization stays active even when two are suspended at
    /// the same moment, and somebody who works in another active one still administers the platform; the sign-in to its database is locked
    /// first (<c>NOLOGIN</c>, its connections ended), then it is marked suspended and the sessions end (review R5-08):
    /// nothing keeps working in its database while the rest is done.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or an error.</returns>
    public async Task<Result<Organization>> SuspendAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var lifecycle = await TryLockAsync(MasterLocks.LifecycleOf(id), RequestWait, cancellationToken);
        await using var hold = lifecycle is null ? null : await administrators.HoldAsync(RequestWait, cancellationToken);
        if (lifecycle is null || hold is null)
        {
            return Busy();
        }

        if (await ReadAsync(id, cancellationToken) is not { } organization)
        {
            return Error.NotFound(Texts.T("Організацію не знайдено."));
        }

        if (!organization.IsActive)
        {
            return Error.Validation(Texts.T("Призупинити можна лише активну організацію."));
        }

        if (await master.Organizations.CountAsync(static o => o.State == OrganizationState.Active, cancellationToken) == 1)
        {
            return Error.Validation(Texts.T("Не можна призупинити останню активну організацію."));
        }

        // The platform's administrators whose only positions are here would lose their rights with it (audit finding TEN-04).
        if (await hold.CheckAsync(new AdministratorsChange { SuspendedOrganization = id }, cancellationToken) is { IsSuccess: false } refused)
        {
            return refused.Error;
        }

        await admin.LockAsync(organization, cancellationToken);
        try
        {
            organization.Suspend();
            await master.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Not suspended after all: its database lets the application in again.
            await admin.UnlockAsync(organization, CancellationToken.None);
            throw;
        }

        registry.Invalidate();
        cache.Changed();

        var people = await master.Memberships.Where(m => m.OrganizationId == id).Select(static m => m.UserId).ToListAsync(cancellationToken);
        var elsewhere = await master.Memberships
            .Where(m => people.Contains(m.UserId) && m.OrganizationId != id)
            .Join(master.Organizations.Where(static o => o.State == OrganizationState.Active), static m => m.OrganizationId, static o => o.Id, static (m, _) => m.UserId)
            .ToListAsync(cancellationToken);
        foreach (var user in await master.Users.Where(u => people.Contains(u.Id) && !elsewhere.Contains(u.Id)).ToListAsync(cancellationToken))
        {
            await identity.InvalidateSessionsAsync(user);
        }

        return organization;
    }

    /// <summary>
    /// Opens a suspended organization again (under its lifecycle lock: a restore of the operator finishes first).
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or an error.</returns>
    public async Task<Result<Organization>> ResumeAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var lifecycle = await TryLockAsync(MasterLocks.LifecycleOf(id), RequestWait, cancellationToken);
        if (lifecycle is null)
        {
            return Busy();
        }

        if (await ReadAsync(id, cancellationToken) is not { } organization)
        {
            return Error.NotFound(Texts.T("Організацію не знайдено."));
        }

        if (organization.State != OrganizationState.Suspended)
        {
            return Error.Validation(Texts.T("Відновити можна лише призупинену організацію."));
        }

        // A restore the process did not finish (review R5-N08) is finished or undone first: the organization resumes with
        // its database and files of one moment.
        // Neither its database nor a restored one beside it: nothing to resume (the marker, if any, stays for a restore).
        if (await admin.DatabaseExistsAsync(organization, cancellationToken) || await admin.RestoreDatabaseExistsAsync(organization, cancellationToken))
        {
            await backups.SettleInterruptedRestoreAsync(organization, lifecycle, cancellationToken);
        }

        if (!await admin.DatabaseExistsAsync(organization, cancellationToken))
        {
            return Error.Validation(Texts.T("Бази даних організації немає на сервері: спершу відновіть її з резервної копії."), "organization_database_missing");
        }

        // The start may have marked it failed (its database was missing or behind then): its roles, privileges and schema
        // are brought in line now, and it serves again without a restart of the server (review R5-N01).
        await admin.RepairAsync(organization, cancellationToken);
        var version = await admin.MigrateAsync(organization, cancellationToken);
        if (version != organization.SchemaVersion)
        {
            organization.Migrated(version, timeProvider.GetUtcNow());
        }

        await admin.UnlockAsync(organization, cancellationToken);
        organization.Activate();
        await master.SaveChangesAsync(cancellationToken);
        schema.Prepared(organization.Id);
        registry.Invalidate();
        cache.Changed();

        // A restored database has new identifiers of the extension types (citext): this process reads them again (other
        // servers of the cabinet restart).
        await using (var connection = new NpgsqlConnection(databases.ConnectionStringOf(organization)))
        {
            await connection.OpenAsync(cancellationToken);
            await connection.ReloadTypesAsync(cancellationToken);
        }

        // An account erased while a restore was under way was erased in the database that went (review R5-C03): the restored
        // one follows before its positions make a member of the person again. The record outside the master names those the
        // master does not hold as erased (review R5-D05).
        var erased = await ErasedAccounts.ReadAsync(master, ledger, cancellationToken);
        await scopes.RunAsync(organization, services => ErasedAccounts.ApplyAsync(
            services.GetRequiredService<OrganizationDbContext>(),
            erased,
            services.GetServices<IMemberTraces>(),
            cancellationToken));

        // A restored backup may hold other positions than the memberships say.
        await Departures.ReconcileAsync(scopes, memberships, organization, timeProvider, cancellationToken);

        // Profiles changed while it was suspended were not copied there.
        var people = await master.Memberships.Where(m => m.OrganizationId == id).Select(static m => m.UserId)
            .Union(master.Participations.Where(p => p.OrganizationId == id).Select(static p => p.UserId))
            .ToListAsync(cancellationToken);
        var profiles = (await master.Users.AsNoTracking().Where(u => people.Contains(u.Id)).ToListAsync(cancellationToken)).Select(MemberProfile.Of).ToList();
        await scopes.RunAsync(organization, services => MemberSync.CopyAsync(services.GetRequiredService<OrganizationDbContext>(), profiles, cancellationToken));
        return organization;
    }

    /// <summary>
    /// Decides the deletion of a suspended organization (audit DB-01) — its database, roles, files and key, its
    /// memberships and participations —: after <see cref="DeletionGraceDays"/>, when the background work carries it out, or at
    /// once, in this call (or by the background work, while the operator archives its trail longer than a request waits:
    /// review R4-W05). Until it is due everything stays whole and <see cref="CancelDeletionAsync"/> takes it back. Its audit
    /// trail is kept by the platform (<see cref="AuditArchives.KeepTrailOfAsync"/>); backups made before stay with the
    /// operator. Asked again for one being deleted, it carries out at once what waited, goes on with what was cut off, and
    /// confirms one that has no valid decision (another version began it, or somebody changed the row).
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="atOnce">Whether to delete it now instead of after the days of grace.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, deleted or being deleted, or an error.</returns>
    public async Task<Result<Organization>> DeleteAsync(Guid id, bool atOnce, CancellationToken cancellationToken)
    {
        // Under the lifecycle lock (review R5-08): a backup or a restore of the operator finishes first, and none begins
        // while the database is dropped.
        await using var lifecycle = await TryLockAsync(MasterLocks.LifecycleOf(id), RequestWait, cancellationToken);
        if (lifecycle is null)
        {
            return Busy();
        }

        if (await ReadAsync(id, cancellationToken) is not { } organization)
        {
            return Error.NotFound(Texts.T("Організацію не знайдено."));
        }

        var now = timeProvider.GetUtcNow();
        var due = atOnce ? now : now.AddDays(DeletionGraceDays);
        var ticket = secrets.SealDeletion(organization, now, due);
        if (organization.State != OrganizationState.Deleting)
        {
            organization.BeginDeletion(ticket, due);
        }
        else if (secrets.ReadDeletion(organization) is not { } decided || (atOnce && decided.Due > now))
        {
            organization.DecideDeletion(ticket, due);
        }
        else if (decided.Due > now)
        {
            return Error.Conflict(Texts.T("Видалення цієї організації вже призначено."));
        }
        else
        {
            // Due, and cut off or failed: it goes on with the decision it has.
            due = decided.Due;
        }

        // Only the master's owner writes the decision: the requests' role cannot, whatever statement it is made to run.
        await masterDatabase.SaveAsOwnerAsync(master, cancellationToken);
        registry.Invalidate();
        if (due > now)
        {
            return organization;
        }

        // The deletion is decided and saved: what the request does not finish (the trail of a large organization takes
        // its time, a client or a proxy that gives up cancels it) the background work finishes within its period, not
        // the next start (OrganizationCreationService; review R5-Q03), once this request's lock is gone.
        // So does a deletion whose trail the operator is archiving: the request waits for that no longer than for any other
        // operation (review R4-W05).
        await FinishDeletionLockedAsync(id, lifecycle, RequestWait, cancellationToken);
        return organization;
    }

    /// <summary>
    /// Takes back the deletion of an organization that is not carried out yet: it is suspended again, as it was before, and
    /// can be resumed. Refused once its database is gone.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or an error.</returns>
    public async Task<Result<Organization>> CancelDeletionAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var lifecycle = await TryLockAsync(MasterLocks.LifecycleOf(id), RequestWait, cancellationToken);
        if (lifecycle is null)
        {
            return Busy();
        }

        if (await ReadAsync(id, cancellationToken) is not { } organization)
        {
            return Error.NotFound(Texts.T("Організацію не знайдено."));
        }

        if (organization.State == OrganizationState.Deleting && !await admin.DatabaseExistsAsync(organization, cancellationToken))
        {
            return Error.Conflict(Texts.T("Базу даних організації вже видалено: скасувати видалення не можна."));
        }

        organization.CancelDeletion();
        await masterDatabase.SaveAsOwnerAsync(master, cancellationToken);
        registry.Invalidate();
        return organization;
    }

    /// <summary>
    /// Finishes the deletion of an organization unless another server (or the request that began it) works on it: a
    /// lock of that organization is held on a connection of its own for the whole work, so its trail is exported and its
    /// database dropped once. A failure or a cancellation leaves it for the next round of the background work; so does the
    /// operator archiving the trail at the moment (review R4-W05), which is no failure.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="wait">Whether to wait for another holder of the organization's lock or of the one of its trail's
    /// archives (then find the organization gone) instead of leaving it to them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether this call finished the deletion.</returns>
    public async Task<bool> FinishDeletionAsync(Guid id, bool wait, CancellationToken cancellationToken)
    {
        var patience = wait ? Timeout.InfiniteTimeSpan : TimeSpan.Zero;
        await using var connection = await TryLockAsync(MasterLocks.LifecycleOf(id), patience, cancellationToken);
        return connection is not null && await FinishDeletionLockedAsync(id, connection, patience, cancellationToken);
    }

    /// <summary>
    /// Finishes the deletion of an organization (also of one whose creation failed): whatever of it still exists. The
    /// audit trail of a deleted one is exported first, and nothing is dropped unless the export succeeded (review I8.4);
    /// a creation that failed has nothing to keep. The state alone removes nothing (audit DB-01), since the role of the
    /// requests may write it: a deletion needs the sealed decision of an administrator for this very database
    /// (<see cref="OrganizationSecrets.ReadDeletion"/>), due by now, and a creation counts as failed only while nobody
    /// worked in its database and its folder holds no file. The lifecycle lock the caller holds is confirmed before the database
    /// is dropped (review R5-W02): a lock whose session ended stops the deletion before it, never in a restore's middle.
    /// </summary>
    /// <param name="organization">The organization (tracked by the master context of this scope).</param>
    /// <param name="held">The organization's lifecycle lock the caller holds (null: a test without one).</param>
    /// <param name="wait">How long to wait while the operator archives the organization's trail (review R4-W05).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the trail was being archived all the while: nothing was changed, and the
    /// deletion is tried again later.</returns>
    /// <exception cref="InvalidOperationException">Nothing shows that the organization may be removed.</exception>
    public async Task<bool> RemoveAsync(Organization organization, MasterLock? held, TimeSpan wait, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var decision = await EnsureRemovableAsync(organization, cancellationToken);
        if (organization.State == OrganizationState.Deleting)
        {
            // Under the lock of the trail's archives, which the operator's audit-archive takes too (review R5-V04): no
            // archive of this trail is written while its earlier ones go to the platform and the trail is exported.
            await using var archiving = await archives.LockTrailAsync(organization.Id, wait, cancellationToken);
            if (archiving is null)
            {
                LogDeletionPutOff(logger, organization.Code);
                return false;
            }

            // The operator's archives of the trail go to the platform's key while the organization's still exists (review
            // R5-Q01) — every one this organization's key opens, whatever code it was written under (review R5-V04); an
            // archive already given to the platform is left as it is, so a deletion finished again does the same. One its key
            // does not read whole is audited and moved aside unchanged: it no longer stops the deletion (reviews R4-V05,
            // R5-V05); its entries that still read are kept in a partial archive the platform reads (review R4-X07).
            var adopted = await archives.AdoptArchivesOfAsync(
                organization,
                async damaged =>
                {
                    LogArchiveDamaged(logger, organization.Code, damaged.Name, damaged.SetAsideAs, damaged.Rescued);
                    var rescued = damaged.RescuedAs is { } partial
                        ? $"Записи, які ще читаються ({damaged.Rescued}), перешифровано ключем платформи в частковий архів {partial}"
                        : "Жодного запису прочитати не вдалося";
                    audit.Add(AuditActions.OrganizationArchiveDamaged, nameof(Organization), organization.Id.ToString(), $"Архів журналу аудиту організації {organization.Code} {damaged.Name} не читається її ключем ({damaged.Error}): його відкладено без змін як {damaged.SetAsideAs}. {rescued}. Ключ організації зникає з її видаленням, тож сам пошкоджений архів кабінет уже не прочитає", AuditTrail.Platform);
                    await master.SaveChangesAsync(cancellationToken);
                },
                cancellationToken);
            var given = adopted == 0 ? string.Empty : $"; архівів журналу, перешифрованих ключем платформи: {adopted}";
            if (await admin.DatabaseExistsAsync(organization, cancellationToken))
            {
                // One archive per deletion (review R4-V04): a deletion finished again finds it with the same content and
                // writes neither the file nor its entry again. An export of an earlier attempt that no longer reads whole
                // (cut off on the disk) is replaced by the fresh one — the database still holds the trail — and audited
                // (review R4-W03), instead of failing every attempt.
                var kept = await archives.KeepTrailOfAsync(organization, held, cancellationToken);
                if (kept.ReplacedDamaged)
                {
                    LogExportReplaced(logger, organization.Code, Path.GetFileName(kept.File!));
                    audit.Add(AuditActions.OrganizationArchiveDamaged, nameof(Organization), organization.Id.ToString(), $"Попередній експорт журналу аудиту організації {organization.Code} {Path.GetFileName(kept.File!)} не читався до кінця (пошкоджений чи обірваний): його замінено новим експортом із бази організації", AuditTrail.Platform);
                    await master.SaveChangesAsync(cancellationToken);
                }

                // An empty trail writes no archive, so its one entry is found by the organization alone (review R5-V05: a
                // deletion that kept failing recorded the empty trail at every attempt).
                if ((kept.File is not null && !kept.Reused) || adopted > 0 || !await IsTrailExportRecordedAsync(organization.Id, kept.Sha256, cancellationToken))
                {
                    var details = kept.File is { } file
                        ? $"Журнал аудиту організації {organization.Code} ({kept.Count} записів, SHA-256 {kept.Sha256}) збережено перед видаленням бази: {Path.GetFileName(file)}{given}"
                        : $"Журнал аудиту організації {organization.Code} порожній: зберігати нічого{given}";
                    audit.Add(AuditActions.OrganizationTrailExported, nameof(Organization), organization.Id.ToString(), details, AuditTrail.Platform);
                    await master.SaveChangesAsync(cancellationToken);
                }
            }
            else if (adopted > 0)
            {
                audit.Add(AuditActions.OrganizationTrailExported, nameof(Organization), organization.Id.ToString(), $"Архіви журналу аудиту організації {organization.Code} перешифровано ключем платформи: {adopted}", AuditTrail.Platform);
                await master.SaveChangesAsync(cancellationToken);
            }
        }

        // Nothing is dropped unless the lifecycle lock is still this deletion's (review R5-W02): a session that ended let a
        // restore or a backup in, and dropping now would take their database from under them.
        await EnsureHeldAsync(held, cancellationToken);
        await admin.DropAsync(organization, cancellationToken);
        var folder = StorageOptions.OrganizationFolder(StorageOptions.RootOf(storage.Value, environment), organization.Id);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        // What an interrupted restore left beside the folder (its marker, review R5-N08) goes with the organization. The
        // removal is on the disk before the registry forgets the organization: files a power failure brings back would
        // belong to nobody (review R5-Y07).
        OrganizationBackups.ForgetRestoreOf(StorageOptions.RootOf(storage.Value, environment), organization.Id);
        if (Path.GetDirectoryName(folder) is { } organizations && Directory.Exists(organizations))
        {
            DurableMoves.Sync(organizations);
        }

        // In an object storage: by the prefix, before the registry forgets the organization; cut off, the next attempt goes on.
        if (stores?.Objects is { } objects)
        {
            await new RestoredObjects(objects, organization.Id).DeleteAllAsync(cancellationToken);
        }

        if (decision is not null && !decision.AtOnce())
        {
            // A deletion at once was audited with its decision; this one was only scheduled then.
            audit.Add(
                AuditActions.OrganizationDeleted,
                nameof(Organization),
                organization.Id.ToString(),
                string.Create(CultureInfo.InvariantCulture, $"Видалено організацію {organization.Code} «{organization.Name}»: видалення призначено {decision.DecidedAt:yyyy-MM-dd HH:mm} UTC"),
                AuditTrail.Platform);
        }

        master.Organizations.Remove(organization);
        await masterDatabase.SaveAsOwnerAsync(master, cancellationToken);
        registry.Invalidate();
        cache.Changed();
        return true;
    }

    /// <summary>
    /// Gives the roles of an organization new random passwords (a request of the administration: it waits for another
    /// operation on the organization at most <see cref="RequestWait"/>).
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or an error.</returns>
    public Task<Result<Organization>> RotatePasswordsAsync(Guid id, CancellationToken cancellationToken)
        => RotatePasswordsAsync(id, RequestWait, cancellationToken);

    /// <summary>
    /// Gives the roles of an organization new random passwords, under its lifecycle lock (review R5-08): a backup signing
    /// in with the old ones, a restore or a start repairing the roles finish first.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="wait">How long to wait for another operation on the organization (the operator's command: until it
    /// is free, <see cref="Timeout.InfiniteTimeSpan"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or an error (409 <c>organization_busy</c> when the wait ended first).</returns>
    public async Task<Result<Organization>> RotatePasswordsAsync(Guid id, TimeSpan wait, CancellationToken cancellationToken)
    {
        await using var lifecycle = await TryLockAsync(MasterLocks.LifecycleOf(id), wait, cancellationToken);
        if (lifecycle is null)
        {
            return Busy();
        }

        if (await ReadAsync(id, cancellationToken) is not { } organization)
        {
            return Error.NotFound(Texts.T("Організацію не знайдено."));
        }

        if (!databases.HasRoles(organization))
        {
            return Error.Validation(Texts.T("База цієї організації не має власних паролів: вона працює з обліковим записом головної бази. Змінювати нічого."));
        }

        if (organization.PendingOwnerPassword is not null)
        {
            return Error.Conflict(Texts.T("Паролі цієї організації вже змінюють."));
        }

        // Two phases: the new passwords are stored first, then the roles get them, then they become the current ones. An
        // interruption in between is settled by the next start (SettlePasswordChangeAsync), never leaving the registry
        // without the passwords the roles have.
        string owner = NewPassword(), app = NewPassword();
        organization.BeginPasswordChange(secrets.ProtectPassword(organization.Id, owner), secrets.ProtectPassword(organization.Id, app));
        await masterDatabase.SaveAsOwnerAsync(master, cancellationToken);
        try
        {
            await admin.ChangePasswordsAsync(organization, owner, app, cancellationToken);
        }
        catch
        {
            // The roles may hold the old or (one of them) the new password: the stored ones stay current and the next
            // start sets them again where they no longer sign in.
            organization.AbandonPasswordChange();
            await masterDatabase.SaveAsOwnerAsync(master, CancellationToken.None);
            throw;
        }

        organization.CompletePasswordChange();
        await masterDatabase.SaveAsOwnerAsync(master, CancellationToken.None);
        registry.Invalidate();
        return organization;
    }

    /// <summary>
    /// Backs up an organization (the operator's <c>backup</c>) under its lifecycle lock (review R5-08): the command
    /// waits for another operation on it, then reads it again — one deleted or being deleted meanwhile is not backed up,
    /// and no rotation of the passwords, restore or deletion begins while <c>pg_dump</c> reads its database. A restore an
    /// ended process left halfway is finished first (review R5-Z01).
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="scheduled">Whether the schedule makes it (the name of its folder says so).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The folder of the backup.</returns>
    /// <exception cref="InvalidOperationException">When the organization is gone or neither active nor suspended.</exception>
    public async Task<string> BackupAsync(Guid id, bool scheduled, CancellationToken cancellationToken)
    {
        await using var lifecycle = await TryLockAsync(MasterLocks.LifecycleOf(id), Timeout.InfiniteTimeSpan, cancellationToken);
        var organization = await ReadAsync(id, cancellationToken) ?? throw new InvalidOperationException("The organization is gone (deleted meanwhile).");
        if (organization.State is not (OrganizationState.Active or OrganizationState.Suspended))
        {
            throw new InvalidOperationException($"The organization {organization.Code} is {organization.State}: only an active or suspended one is backed up.");
        }

        return await backups.BackupAsync(organization, scheduled, lifecycle, cancellationToken);
    }

    /// <summary>
    /// Restores a backup into an organization (the operator's <c>restore</c>) under its lifecycle lock (review R5-08): the
    /// command waits for another operation on it, then reads it again, so a deletion or a resumption that began meanwhile
    /// is never raced — it must still be suspended (<see cref="OrganizationBackups.RestoreAsync"/>). The lock of its
    /// trail's archives is held too: the trail that goes is kept in one (audit finding DB-04).
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="folder">The backup folder.</param>
    /// <param name="withoutTrail">Whether to go on when its current audit trail cannot be kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="InvalidOperationException">When the organization is gone.</exception>
    public async Task<RestoreOutcome> RestoreAsync(Guid id, string folder, bool withoutTrail, CancellationToken cancellationToken)
    {
        await using var lifecycle = await TryLockAsync(MasterLocks.LifecycleOf(id), Timeout.InfiniteTimeSpan, cancellationToken);
        var organization = await ReadAsync(id, cancellationToken) ?? throw new InvalidOperationException("The organization is gone (deleted meanwhile).");
        if (!withoutTrail)
        {
            organization.EnsureRestorable();
        }

        await using var trail = await archives.LockTrailAsync(id, Timeout.InfiniteTimeSpan, cancellationToken);
        return await backups.RestoreAsync(organization, folder, withoutTrail, lifecycle, cancellationToken);
    }

    /// <summary>
    /// Settles a rotation of the passwords an interruption left (the start, before the roles are repaired): the new
    /// passwords become current when the roles sign in with them; when the server refuses them they are forgotten and the
    /// repair sets the current ones again; a server that tells neither (down, out of connections) fails the preparation and
    /// both stay (review R4-X07).
    /// </summary>
    /// <param name="organization">The organization (tracked by this scope's master context).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether a rotation was settled.</returns>
    public async Task<bool> SettlePasswordChangeAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (organization.PendingOwnerPassword is not { } owner || organization.PendingAppPassword is not { } app)
        {
            return false;
        }

        if (await admin.SignInWithAsync(organization, secrets.UnprotectPassword(organization.Id, owner), secrets.UnprotectPassword(organization.Id, app), cancellationToken))
        {
            organization.CompletePasswordChange();
        }
        else
        {
            organization.AbandonPasswordChange();
        }

        await masterDatabase.SaveAsOwnerAsync(master, cancellationToken);
        return true;
    }

    /// <summary>
    /// Removes what a failed creation created (roles, database, files, the registry row) — only while the organization is
    /// still being created (review R5-Q06): it is read again from the database, under the lifecycle lock its caller
    /// holds, and one that became active (a save whose answer was lost after it activated it), suspended or is being
    /// deleted is never touched.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="held">The lifecycle lock the caller holds (null: a test without one).</param>
    /// <returns><see langword="true"/> when it was still being created and is removed; <see langword="false"/> when it is
    /// gone or in another state (left as it is).</returns>
    internal async Task<bool> RemoveFailedCreationAsync(Guid id, MasterLock? held = null)
    {
        master.ChangeTracker.Clear();
        if (await master.Organizations.FirstOrDefaultAsync(o => o.Id == id, CancellationToken.None) is not { State: OrganizationState.Creating } stored)
        {
            return false;
        }

        return await RemoveAsync(stored, held, TimeSpan.Zero, CancellationToken.None);
    }

    /// <summary>
    /// A random password of a role (256 bits, URL-safe).
    /// </summary>
    /// <returns>The password.</returns>
    private static string NewPassword() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// The answer to a request that found another operation on the organization under way (review R5-08).
    /// </summary>
    /// <returns>409 <c>organization_busy</c>.</returns>
    private static Error Busy()
        => Error.Conflict(Texts.T("З організацією зараз виконується інша дія (резервне копіювання, відновлення, зміна паролів, призупинення чи видалення). Спробуйте за хвилину."), "organization_busy");

    /// <summary>
    /// Confirms that the caller still holds its lock before a step that cannot be undone (review R5-W02).
    /// </summary>
    /// <param name="held">The lock, or <see langword="null"/> when the caller holds none (a test).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static Task EnsureHeldAsync(MasterLock? held, CancellationToken cancellationToken)
        => held is null ? Task.CompletedTask : held.EnsureHeldAsync(cancellationToken);

    /// <summary>
    /// Logs that the export of a trail an earlier attempt of the deletion wrote did not read whole and was replaced by a
    /// fresh one (review R4-W03).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="name">The archive's file name.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The export {Name} of the audit trail of the organization {Code} being deleted did not read whole (damaged or cut off); it was replaced by a fresh export of its database")]
    private static partial void LogExportReplaced(ILogger logger, string code, string name);

    /// <summary>
    /// Logs a removal the registry asks for that nobody decided (audit DB-01): somebody or something changed the row.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="state">The state its row says.</param>
    /// <param name="reason">Why nothing is removed.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The registry says {State} of the organization {Code}, but {Reason}. Nothing of it is removed: its row in the table organizations was probably changed past the cabinet. Find out who did it; a platform administrator then cancels the deletion on the organization's page or confirms it there (docs/ORGANIZATION-DATABASES.md)")]
    private static partial void LogRemovalRefused(ILogger logger, string code, OrganizationState state, string reason);

    /// <summary>
    /// Logs that the background work created an organization.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The organization {Code} was created")]
    private static partial void LogCreated(ILogger logger, string code);

    /// <summary>
    /// Logs that a creation failed (what it created is removed).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The creation of the organization {Code} failed; what it created is removed")]
    private static partial void LogCreationFailed(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Logs that a creation failed but the organization is no longer being created: it is left as it is.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The organization {Code} is no longer being created; what a failed step of its creation left is not removed")]
    private static partial void LogNoLongerCreating(ILogger logger, string code);

    /// <summary>
    /// Logs an earlier archive of the trail of an organization being deleted that its key does not read whole, moved aside
    /// (reviews R4-V05, R5-V05).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="name">The archive's file name.</param>
    /// <param name="setAsideAs">The name it is kept under.</param>
    /// <param name="rescued">The entries that still read, kept in a partial archive of the platform's.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "An audit archive {Name} of the organization {Code} being deleted cannot be read with its key (damaged); it is kept unchanged as {SetAsideAs}, its {Rescued} entries that still read are kept in a partial archive of the platform's, and the deletion goes on — the organization's key goes with it, so the cabinet cannot read that file any more")]
    private static partial void LogArchiveDamaged(ILogger logger, string code, string name, string setAsideAs, long rescued);

    /// <summary>
    /// Logs that a deletion waits for the operator's archiving of the organization's trail (review R4-W05).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The deletion of the organization {Code} is put off: its audit trail is being archived; it is tried again at the next round")]
    private static partial void LogDeletionPutOff(ILogger logger, string code);

    /// <summary>
    /// Logs that the failure of a deletion could not be kept for the organization's card (the deletion's own failure is
    /// the one reported).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure of the save.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The failure of a deletion could not be recorded in the registry")]
    private static partial void LogFailureNotRecorded(ILogger logger, Exception exception);

    /// <summary>
    /// Logs that what a failed creation created could not be removed (the next round tries the creation again).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "What the failed creation of the organization {Code} created could not be removed; it is tried again")]
    private static partial void LogRemovalFailed(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Registers a new organization: checks the code, the database and roles of that name, and saves the registry row
    /// (state <see cref="OrganizationState.Creating"/>) with new secrets and the choice of the root unit.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The name.</param>
    /// <param name="shortName">The abbreviation.</param>
    /// <param name="typeId">The unit type of the root.</param>
    /// <param name="sortOrder">The display order of the root.</param>
    /// <param name="requestedBy">Who asks for it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The registered organization (tracked), or an error.</returns>
    private async Task<Result<Organization>> RegisterAsync(string code, string name, string? shortName, Guid typeId, int sortOrder, Guid? requestedBy, CancellationToken cancellationToken)
    {
        var normalized = Guard.Code(code, OrganizationUnit.CodeMaxLength);
        var databaseName = databases.NameFor(normalized);
        if (await master.Organizations.AnyAsync(o => o.Code == normalized, cancellationToken))
        {
            return Error.Conflict(Texts.T("Організація з кодом «{0}» вже існує.", normalized));
        }

        if (await RefuseCodeAsync(normalized, null, cancellationToken) is { } refused)
        {
            return refused;
        }

        var organization = new Organization(Guid.CreateVersion7(), normalized, name, databaseName, shortName);

        // A database or roles of that name that the registry does not know are someone else's (or a deleted
        // organization's that a restore may still need): a new organization never takes them over, and its failure
        // would drop them.
        if (await admin.ExistsAsync(organization, cancellationToken))
        {
            return Error.Conflict(Texts.T("На сервері вже є база даних або ролі «{0}». Оберіть інший код або приберіть їх.", databaseName));
        }

        organization.BeginCreation(
            databases.SeparateRoles ? secrets.ProtectPassword(organization.Id, NewPassword()) : null,
            databases.SeparateRoles ? secrets.ProtectPassword(organization.Id, NewPassword()) : null,
            keys.NewFor(organization.Id),
            typeId,
            sortOrder,
            requestedBy);
        master.Organizations.Add(organization);
        await master.SaveChangesAsync(cancellationToken);
        registry.Invalidate();
        return organization;
    }

    /// <summary>
    /// Why an organization may not take a new code: a reserved word (<see cref="OrganizationCodes"/>), or a code whose
    /// database name is another organization's — the one it has, or the one its own code gives (review TEN-N1:
    /// <c>FUND-OLD</c> and <c>FUND_OLD</c> are one database).
    /// </summary>
    /// <param name="code">The normalized code.</param>
    /// <param name="own">The organization that takes it (null: a new one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> RefuseCodeAsync(string code, Guid? own, CancellationToken cancellationToken)
    {
        if (OrganizationCodes.RefusalOf(code) is { } reserved)
        {
            return Error.Validation(reserved);
        }

        var databaseName = databases.NameFor(code);
        var others = await master.Organizations.AsNoTracking()
            .Where(o => o.Id != own)
            .Select(static o => new { o.Code, o.DatabaseName })
            .ToListAsync(cancellationToken);
        var same = others.Find(o => o.DatabaseName == databaseName || databases.NameFor(o.Code) == databaseName);
        return same is null
            ? null
            : Error.Conflict(Texts.T("Код «{0}» дає назву бази даних «{1}», яку вже займає організація «{2}». Оберіть інший код.", code, databaseName, same.Code));
    }

    /// <summary>
    /// Makes sure an organization may be removed (audit DB-01): one being deleted by the sealed decision for this very
    /// database, due by now; one being created only while nobody worked in its database and its folder holds no file.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The decision (null for a creation that failed).</returns>
    /// <exception cref="InvalidOperationException">It may not be removed.</exception>
    private async Task<DeletionDecision?> EnsureRemovableAsync(Organization organization, CancellationToken cancellationToken)
    {
        string? refusal = null;
        DeletionDecision? decision = null;
        if (organization.State == OrganizationState.Deleting)
        {
            decision = secrets.ReadDeletion(organization);
            if (decision is null)
            {
                refusal = "no valid decision of a platform administrator to delete it is stored";
            }
            else if (decision.Due > timeProvider.GetUtcNow())
            {
                refusal = string.Create(CultureInfo.InvariantCulture, $"its deletion is due only at {decision.Due:u}");
            }
        }
        else if (organization.State != OrganizationState.Creating)
        {
            refusal = "only one being deleted or whose creation failed is removed";
        }
        else if (await admin.HoldsWorkAsync(organization, cancellationToken))
        {
            refusal = "people already worked in its database";
        }
        else if (StorageOptions.OrganizationFolder(StorageOptions.RootOf(storage.Value, environment), organization.Id) is var folder
            && Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any())
        {
            refusal = $"its folder {folder} holds files";
        }
        else if (stores?.Objects is { } objects && await objects.HoldsAsync(BlobNames.PrefixOf(organization.Id), cancellationToken))
        {
            refusal = $"{objects.AddressOf(BlobNames.PrefixOf(organization.Id))} holds files";
        }

        if (refusal is null)
        {
            return decision;
        }

        LogRemovalRefused(logger, organization.Code, organization.State, refusal);
        throw new InvalidOperationException($"The organization {organization.Code} ({organization.State}) is not removed: {refusal}.");
    }

    /// <summary>
    /// Records the step a creation has reached (the administrator's page shows it).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task StepAsync(Organization organization, OrganizationCreationStep step, CancellationToken cancellationToken)
    {
        if (organization.CreationStep is { } reached && reached >= step)
        {
            return;
        }

        organization.Advance(step);
        await master.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Removes what a failed creation created and records the failure in the platform's trail (the administrator who
    /// asked for it no longer waits for an answer).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="held">The lifecycle lock the caller holds.</param>
    /// <returns>A task.</returns>
    private async Task FailCreationAsync(Organization organization, Exception exception, MasterLock? held)
    {
        LogCreationFailed(logger, organization.Code, exception);
        var (code, name, requestedBy) = (organization.Code, organization.Name, organization.RequestedBy);
        try
        {
            if (!await RemoveFailedCreationAsync(organization.Id, held))
            {
                // Not being created any more (activated by a save whose answer was lost, or gone): nothing of it is
                // removed, and no failure is recorded for a creation that is no longer under way.
                LogNoLongerCreating(logger, code);
                return;
            }
        }
        catch (Exception removal)
        {
            // The next round finds it still being created and tries again.
            LogRemovalFailed(logger, code, removal);
            return;
        }

        var reason = exception.Message.Length <= FailureMessageLength ? exception.Message : exception.Message[..FailureMessageLength];
        var who = requestedBy is { } id ? await master.Users.AsNoTracking().Where(u => u.Id == id).Select(static u => u.Email).FirstOrDefaultAsync(CancellationToken.None) : null;
        await audit.WriteAsync(AuditActions.OrganizationCreationFailed, requestedBy, who, $"Не вдалося створити організацію {code} «{name}»: {exception.GetType().Name}: {reason}", CancellationToken.None);
    }

    /// <summary>
    /// Whether the platform's trail already names the export of an organization's trail with this content (an earlier
    /// attempt of the same deletion wrote the archive and its entry).
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="sha256">The SHA-256 of the archive's content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the entry is there.</returns>
    private async Task<bool> IsTrailExportRecordedAsync(Guid id, string? sha256, CancellationToken cancellationToken)
    {
        var entity = id.ToString();
        var digest = sha256 ?? string.Empty;
        return await master.AuditEntries.AsNoTracking()
            .AnyAsync(e => e.Action == AuditActions.OrganizationTrailExported && e.EntityId == entity && e.Details != null && e.Details.Contains(digest), cancellationToken);
    }

    /// <summary>
    /// Finishes the deletion of an organization under its lifecycle lock, which the caller holds. A failure is kept with
    /// its moment in the registry for the organization's card (review R5-V05) and passed on.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="held">The lifecycle lock the caller holds.</param>
    /// <param name="wait">How long to wait while the operator archives the organization's trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether this call finished the deletion.</returns>
    private async Task<bool> FinishDeletionLockedAsync(Guid id, MasterLock? held, TimeSpan wait, CancellationToken cancellationToken)
    {
        // Read after the lock, from the database (this scope may track it from before): the holder before may have
        // finished it. One whose deletion is not due yet is left alone.
        var now = timeProvider.GetUtcNow();
        if (!await master.Organizations.AsNoTracking().AnyAsync(o => o.Id == id && o.State == OrganizationState.Deleting && (o.DeleteAfter == null || o.DeleteAfter <= now), cancellationToken))
        {
            return false;
        }

        var organization = await master.Organizations.FirstAsync(o => o.Id == id, cancellationToken);
        await master.Entry(organization).ReloadAsync(cancellationToken);
        try
        {
            return await RemoveAsync(organization, held, wait, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            await RecordDeletionFailureAsync(id, exception);
            throw;
        }
    }

    /// <summary>
    /// Keeps why an attempt of a deletion failed and when (<see cref="Organization.DeletionError"/>), beside the context's
    /// unsaved changes, which belong to the attempt that failed.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="failure">The failure.</param>
    /// <returns>A task.</returns>
    private async Task RecordDeletionFailureAsync(Guid id, Exception failure)
    {
        var (error, now) = (DeletionFailure.Describe(failure), timeProvider.GetUtcNow());
        try
        {
            await master.Organizations
                .Where(o => o.Id == id && o.State == OrganizationState.Deleting)
                .ExecuteUpdateAsync(set => set.SetProperty(static o => o.DeletionError, error).SetProperty(static o => o.DeletionFailedAt, now), CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The master that failed the deletion may refuse this too.
            LogFailureNotRecorded(logger, exception);
        }
    }

    /// <summary>
    /// Reads an organization from the database under its lock: the values the database holds now, also when this scope
    /// tracked it from an earlier read.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization (tracked), or <see langword="null"/> when it is gone.</returns>
    private async Task<Organization?> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await master.Organizations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) is not { } organization)
        {
            return null;
        }

        await master.Entry(organization).ReloadAsync(cancellationToken);
        return organization;
    }

    /// <summary>
    /// Takes a PostgreSQL advisory lock of the master database on a connection of its own (no pool): it is held until the
    /// connection is disposed, also when the work fails or the process ends (<see cref="MasterLocks"/>).
    /// </summary>
    /// <param name="key">The name of the lock.</param>
    /// <param name="wait">How long to wait while another one holds it (<see cref="TimeSpan.Zero"/>: not at all,
    /// <see cref="Timeout.InfiniteTimeSpan"/>: until it is free, only the cancellation ends the wait).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lock, or <see langword="null"/> when another one held it all the while.</returns>
    private Task<MasterLock?> TryLockAsync(string key, TimeSpan wait, CancellationToken cancellationToken)
        => MasterLocks.TakeAsync(master.Database.GetConnectionString() ?? throw new InvalidOperationException("The master database has no connection string."), key, wait, cancellationToken);
}
