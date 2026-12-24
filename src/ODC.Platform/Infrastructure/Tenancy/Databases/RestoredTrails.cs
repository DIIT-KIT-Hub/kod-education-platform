using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The audit trails around a restore (audit finding DB-04): replacing a database with an older one takes the entries
/// written since the backup away, and its older chain would look cut off to the copies of the checkpoints kept outside the
/// database.
/// <list type="number">
/// <item><see cref="KeepAsync"/> verifies the trail that is about to go and keeps it whole — entries, links and
/// checkpoints — in an archive of the platform's.</item>
/// <item><see cref="RecordAsync"/> writes an <see cref="AuditActions.OrganizationRestored"/> entry into the restored
/// database before it takes its place, naming the backup, that archive and the last links of both. Only when both chains
/// verified whole — the restored one against the checkpoints kept outside up to the moment of the backup — an
/// <see cref="AuditCheckpointKind.Accepted"/> checkpoint follows it: the restore explains everything the verification would
/// miss, so it goes on from there. A break found in either is written into the entry and nothing is accepted: every
/// verification reports it until the operator accepts the trail (<c>audit-verify accept</c>), so a restore hides no
/// tampering. Neither is anything accepted when the trail could not be kept.</item>
/// <item><see cref="AnnounceAsync"/> writes the same entry into the platform's trail once the restored database serves,
/// exactly once however often a cut-off restore is finished.</item>
/// </list>
/// </summary>
/// <param name="archives">The audit archives.</param>
/// <param name="databases">The organizations' connection strings.</param>
/// <param name="keys">The key of the chains.</param>
/// <param name="anchors">The checkpoints kept outside the databases.</param>
/// <param name="scopes">Creates the scope of the platform's entry.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class RestoredTrails(
    AuditArchives archives,
    OrganizationDatabases databases,
    AuditChainKeys keys,
    AuditAnchors anchors,
    IServiceScopeFactory scopes,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The longest details of an entry (<c>audit_entries.details</c>).
    /// </summary>
    private const int DetailsLength = 2000;

    /// <summary>
    /// Who acts in the entries written without the application (like the operator's <c>audit-archive</c>).
    /// </summary>
    private const string Actor = "restore";

    /// <summary>
    /// Keeps the current trail of an organization before its database is replaced. The caller holds the lock of the
    /// trail's archives (<see cref="AuditArchives.LockTrailAsync"/>) and the organization is suspended.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="held">The organization's lifecycle lock (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was kept, and whether its chain was whole.</returns>
    internal async Task<ReplacedTrail> KeepAsync(Organization organization, MasterLock? held, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(cancellationToken);
        var trail = AuditChain.TrailOf(organization.Id);
        var connectionString = ConnectionStringOf(organization, organization.DatabaseName);
        AuditChainReport report;
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync(cancellationToken);
            report = await AuditChain.VerifyAsync(connection, key, trail, anchors.Read(trail, key.Id), full: true, cancellationToken);
        }

        var archive = await archives.KeepReplacedTrailAsync(organization, connectionString, held, cancellationToken);
        return new ReplacedTrail(archive.File is null ? null : archive, report.HeadSequence, report.IsWhole ? null : Describe(report), null);
    }

    /// <summary>
    /// Records a restore in the restored database (as its owner, before it replaces the organization's one) and lets its
    /// chain go on when the restore explains the whole difference.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The restored database.</param>
    /// <param name="backup">The backup's manifest.</param>
    /// <param name="replaced">What became of the trail that goes.</param>
    /// <param name="erased">How many copies of erased accounts were erased again.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the restore, the text of its entries, and why the chain does not go on by itself, if it
    /// does not.</returns>
    internal async Task<(Guid Restore, string Details, string? Problems)> RecordAsync(Organization organization, string database, BackupManifest backup, ReplacedTrail replaced, int erased, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(cancellationToken);
        var trail = AuditChain.TrailOf(organization.Id);
        var restore = Guid.CreateVersion7();
        await using var connection = new NpgsqlConnection(ConnectionStringOf(organization, database));
        await connection.OpenAsync(cancellationToken);

        // The checkpoints of after the backup are of the trail that goes; those of before must be in the restored one.
        var report = await AuditChain.VerifyAsync(connection, key, trail, anchors.Read(trail, key.Id, backup.CreatedAt), full: true, cancellationToken);
        List<string> problems = [];
        if (replaced.Lost is { } lost)
        {
            problems.Add($"журнал до відновлення не збережено: {lost}");
        }

        if (replaced.Breaks is { } breaks)
        {
            problems.Add($"порушення ланцюжка до відновлення: {breaks}");
        }

        if (!report.IsWhole)
        {
            problems.Add($"порушення ланцюжка в резервній копії: {Describe(report)}");
        }

        var details = Describe(organization, backup, restore, replaced, report.HeadSequence, erased, problems);
        var now = timeProvider.GetUtcNow();
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var entry = Guid.CreateVersion7();
        await using (var command = new NpgsqlCommand(
            "INSERT INTO audit_entries (id, occurred_at, action, user_id, user_name, entity_type, entity_id, details, ip_address, changes) VALUES (@id, @now, @action, NULL, @name, @type, @entity, @details, NULL, NULL)",
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("id", entry);
            command.Parameters.AddWithValue("now", now);
            command.Parameters.AddWithValue("action", AuditActions.OrganizationRestored);
            command.Parameters.AddWithValue("name", Actor);
            command.Parameters.AddWithValue("type", nameof(Organization));
            command.Parameters.AddWithValue("entity", organization.Id.ToString());
            command.Parameters.AddWithValue("details", details);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (problems.Count == 0)
        {
            // Whole: nothing is outside the chain but this entry (or a trail whose chain had not begun, taken in with it).
            var (_, sequence, hash) = await AuditChain.AdoptAsync(connection, transaction, key, trail, cancellationToken);
            await AuditChain.WriteCheckpointAsync(connection, transaction, key, trail, AuditCheckpointKind.Accepted, sequence, hash, now, cancellationToken);
        }
        else
        {
            await AuditChain.AppendAsync(connection, transaction, key, trail, [entry], cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return (restore, details, problems.Count == 0 ? null : string.Join("; ", problems));
    }

    /// <summary>
    /// Writes the entry of a restore into the platform's trail, unless it is there already (a restore finished again).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="restore">The identifier of the restore.</param>
    /// <param name="details">The text of the entry (it names the identifier).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task AnnounceAsync(Organization organization, Guid restore, string details, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var id = organization.Id.ToString();
        var mark = restore.ToString("N", CultureInfo.InvariantCulture);
        if (await context.AuditEntries.AnyAsync(e => e.Action == AuditActions.OrganizationRestored && e.EntityId == id && e.Details != null && e.Details.Contains(mark), cancellationToken))
        {
            return;
        }

        // Named like the entry in the restored trail, also when a resumption or a start finishes a restore cut off: whoever
        // resumes the organization did not restore it.
        context.AuditEntries.Add(new AuditEntry(timeProvider.GetUtcNow(), AuditActions.OrganizationRestored, null, Actor, nameof(Organization), id, details, null));
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The text of a restore's entries. The identifier and the evidence come first: a long list of breaks is what a cut
    /// takes.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="backup">The backup's manifest.</param>
    /// <param name="restore">The identifier of the restore.</param>
    /// <param name="replaced">What became of the trail that goes.</param>
    /// <param name="restoredLink">The last link of the restored trail.</param>
    /// <param name="erased">How many copies of erased accounts were erased again.</param>
    /// <param name="problems">What the restore does not explain.</param>
    /// <returns>The text.</returns>
    private static string Describe(Organization organization, BackupManifest backup, Guid restore, ReplacedTrail replaced, long restoredLink, int erased, List<string> problems)
    {
        var dump = backup.Parts.FirstOrDefault(static part => part.Name == OrganizationBackups.DumpFile)?.Sha256;
        var text = string.Create(CultureInfo.InvariantCulture, $"Організацію {organization.Code} «{organization.Name}» відновлено з резервної копії {backup.BackupId:N} від {backup.CreatedAt.ToUniversalTime():O} (SHA-256 дампа {dump}); відновлення {restore:N}. ");
        text += replaced.Archive is { File: { } file } archive
            ? string.Create(CultureInfo.InvariantCulture, $"Попередній журнал аудиту збережено: {Path.GetFileName(file)}, рядків {archive.Count}, SHA-256 {archive.Sha256}. ")
            : "Попереднього журналу аудиту не збережено. ";
        text += string.Create(CultureInfo.InvariantCulture, $"Остання ланка до відновлення: {replaced.LastLink}, у резервній копії: {restoredLink}. ");
        if (erased > 0)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"Повторно знеособлено облікових записів: {erased}. ");
        }

        text += problems.Count == 0 ? "Ланцюжок продовжено від цього запису" : $"Ланцюжок не прийнято: {string.Join("; ", problems)}";
        return text.Length <= DetailsLength ? text : text[..(DetailsLength - 1)] + "…";
    }

    /// <summary>
    /// The breaks of a chain with their number.
    /// </summary>
    /// <param name="report">The verification.</param>
    /// <returns>The text.</returns>
    private static string Describe(AuditChainReport report) => string.Create(CultureInfo.InvariantCulture, $"{report.BreakCount} ({report.Describe()})");

    /// <summary>
    /// The owner's connection to a database of the organization, outside the pools: the database is renamed or dropped
    /// next.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database.</param>
    /// <returns>The connection string.</returns>
    private string ConnectionStringOf(Organization organization, string database)
        => new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(organization)) { Database = database, Pooling = false }.ConnectionString;
}
