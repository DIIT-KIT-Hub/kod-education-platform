using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The end of a restore of the platform (<see cref="PlatformBackups.RestoreAsync"/>): what a master brought back from a copy
/// must lose before anybody uses it. A durable marker beside the platform's folder (<c>platform.restoring</c>), written
/// before the dump goes in and removed last, says that this is still to be done, so a command cut off at any moment
/// (review R5-C06) is finished by the next start, before it serves a request, or by the same command run again; every other
/// command of the operator refuses meanwhile.
/// <para>
/// The marker alone never says that a copy is in the master (reviews R5-D01, R5-D06). It is written again with the moment
/// the dump went in once <c>pg_restore</c> returned (<see cref="PlatformRestoreMarker.LoadedAt"/>), and a start or a
/// <c>migrate</c> looks at it before the master's migration (<see cref="EnsureDumpWentInAsync"/>): beside a master without
/// tables it stops — a migration would create empty tables, which the restore run again refuses —, and beside a master that
/// holds tables while nothing records that the dump went in it stops too, since finishing would end every sign-in and
/// record a restore that may never have happened. Nothing but a finished restore or the operator removes the marker.
/// </para>
/// <list type="number">
/// <item>Every sign-in of the copy ends, and whatever else a module lets somebody in with (<see cref="ICredentialCopies"/>:
/// the API keys): one revoked since would work again.</item>
/// <item>Accounts erased since the copy are erased again (review R5-C03, <see cref="ErasureLedger"/>).</item>
/// <item>An organization the copy holds as being deleted is suspended again (review R5-C02): the decision is of the past —
/// it may have been cancelled since, or the organization restored from its own backup — and would drop a database at the
/// next round of the background work.</item>
/// <item>The restore is recorded in the platform's trail, once, in the save that cancels the deletions.</item>
/// </list>
/// </summary>
/// <param name="master">The master database's accounts.</param>
/// <param name="scopes">Creates the scopes of the restored platform.</param>
/// <param name="ledger">The record of the erasures.</param>
/// <param name="accounts">Erases accounts again.</param>
/// <param name="registry">The registry of organizations in memory.</param>
/// <param name="storage">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="stores">Where the files are (null: the private folder); in an object storage the marker is an object
/// beside the platform's files, so every server sees it.</param>
/// <param name="configuration">The configuration (null: the defaults), for the name of the log's table, which may be in
/// the master.</param>
public sealed partial class PlatformRestoreCompletion(
    MasterDatabase master,
    IServiceScopeFactory scopes,
    ErasureLedger ledger,
    AccountAnonymization accounts,
    OrganizationRegistry registry,
    IOptions<StorageOptions> storage,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<PlatformRestoreCompletion> logger,
    BlobStores? stores = null,
    IConfiguration? configuration = null)
{
    /// <summary>
    /// The name of the marker in an object storage.
    /// </summary>
    internal const string MarkerObject = "platform" + OrganizationBackups.RestoringSuffix;

    /// <summary>
    /// Who acts in the entries of a restore (<see cref="RestoredTrails"/> writes the same).
    /// </summary>
    private const string Actor = "restore";

    /// <summary>
    /// Gets the marker's path.
    /// </summary>
    internal string MarkerFile => StorageOptions.PlatformFolder(StorageOptions.RootOf(storage.Value, environment)) + OrganizationBackups.RestoringSuffix;

    /// <summary>
    /// Gets where the marker is, for a message.
    /// </summary>
    private string Place => stores?.Objects is { } objects ? objects.AddressOf(MarkerObject) : MarkerFile;

    /// <summary>
    /// Whether the marker of an unfinished restore is in the folder.
    /// </summary>
    /// <returns>The result.</returns>
    public bool IsPending() => File.Exists(MarkerFile);

    /// <summary>
    /// Whether a restore of the platform is not finished, wherever the files are.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    /// <exception cref="IOException">When the object storage does not answer: a copy may be there, so nothing goes on.</exception>
    public async Task<bool> IsPendingAsync(CancellationToken cancellationToken)
        => stores?.Objects is { } objects ? await objects.FindAsync(MarkerObject, cancellationToken) is not null : IsPending();

    /// <summary>
    /// Stops a start or a <c>migrate</c> that meets the marker of an unfinished restore beside a master it must not touch
    /// (reviews R5-D01, R5-D06), before the master's migration: a master without tables, which the dump never got into —
    /// migrated, it would hold empty tables, the marker would mean nothing and the restore run again would refuse it,
    /// while the backup is intact —, and a master that holds tables while the marker does not say that the dump went in.
    /// Without a marker, or with one whose dump went in, nothing happens.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When the restore must be run again, or the marker removed, first.</exception>
    public async Task EnsureDumpWentInAsync(CancellationToken cancellationToken)
    {
        if (await ReadAsync(cancellationToken) is not { } marker)
        {
            return;
        }

        if (!await HoldsTablesAsync(cancellationToken))
        {
            throw new InvalidOperationException(DescribeEmpty(marker));
        }

        if (marker.LoadedAt is null)
        {
            throw new InvalidOperationException(DescribeUnrecorded(marker));
        }
    }

    /// <summary>
    /// Finishes a restore an ended process left, once the master is migrated and its application role prepared. Only a
    /// marker that records that the dump went in is finished (review R5-D06), and a marker is never removed without the
    /// restore finished (review R5-D01): the start has looked at it before the migration
    /// (<see cref="EnsureDumpWentInAsync"/>), and what it let pass is finished here or stops the start.
    /// </summary>
    /// <param name="start">The start's lock, which the caller holds.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done, or <see langword="null"/> when no restore was left to finish.</returns>
    /// <exception cref="InvalidOperationException">When the marker does not record that the dump went in, or the master
    /// holds no account (every copy has one).</exception>
    public async Task<PlatformRestoreOutcome?> SettleAsync(MasterLock start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);
        if (await ReadAsync(cancellationToken) is not { } marker)
        {
            return null;
        }

        if (marker.LoadedAt is null)
        {
            throw new InvalidOperationException(DescribeUnrecorded(marker));
        }

        LogFinishing(logger, marker.BackupId, Place);
        if (await FinishAsync(marker, start, cancellationToken) is { } outcome)
        {
            LogFinished(logger, outcome.DeletionsCancelled.Count, outcome.ErasedAgain, outcome.ErasuresKnown, outcome.ErasuresRefused);
            return outcome;
        }

        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A restore of the platform from the backup {marker.BackupId:N} of {marker.BackupCreatedAt:u} is not finished ({Place}): its marker says that the dump went into the master database {master.DatabaseName}, yet that database holds no account, and every copy has one. If the restore is still wanted, drop the database and run it again with the same folder (restore platform FOLDER); if a new cabinet begins here, remove the marker (docs/ORGANIZATION-DATABASES.md)."));
    }

    /// <summary>
    /// Whether the master holds anything but the log's table: the dump goes in whole or not at all, into a master that
    /// held nothing, so tables there are the copy's — or those of a migration that ran on the empty master.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    internal async Task<bool> HoldsTablesAsync(CancellationToken cancellationToken)
    {
        // The connection string of the owner's contexts (MasterDatabase.OwnerContext), reloaded after the dump got in.
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p') AND c.relname <> @log", connection);
        command.Parameters.AddWithValue("log", configuration?["Logs:DatabaseTable"] is { Length: > 0 } table ? table : "logs");
        return await command.ExecuteScalarAsync(cancellationToken) is not 0L;
    }

    /// <summary>
    /// Reads the marker.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The marker, or <see langword="null"/> when no restore is left to finish.</returns>
    /// <exception cref="InvalidOperationException">When it does not read (it is written whole or not at all).</exception>
    internal async Task<PlatformRestoreMarker?> ReadAsync(CancellationToken cancellationToken)
    {
        await using var content = await OpenAsync(cancellationToken);
        if (content is null)
        {
            return null;
        }

        try
        {
            return await JsonSerializer.DeserializeAsync<PlatformRestoreMarker>(content, BackupFolder.Json, cancellationToken) ?? throw new JsonException("It is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The marker of an unfinished restore of the platform ({Place}) does not read. Drop the master database, remove the marker and restore the platform again (docs/DEPLOYMENT.md).", exception);
        }
    }

    /// <summary>
    /// Writes the marker durably.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task WriteAsync(PlatformRestoreMarker marker, CancellationToken cancellationToken)
    {
        if (stores?.Objects is { } objects)
        {
            await objects.WriteAsync(MarkerObject, replace: true, (target, token) => JsonSerializer.SerializeAsync(target, marker, BackupFolder.Json, token), cancellationToken);
            return;
        }

        // The marker stands beside the platform's folder; on a server that never stored a file its parent is new.
        DurableMoves.CreatePrivateFolder(Path.GetDirectoryName(MarkerFile)!);
        var temporary = MarkerFile + OrganizationBackups.TemporarySuffix;
        File.Delete(temporary);
        await BackupFolder.WriteAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(marker, BackupFolder.Json), cancellationToken);
        DurableMoves.MoveFile(temporary, MarkerFile, overwrite: true);
    }

    /// <summary>
    /// Does what a restored master needs and removes the marker. Every step may run again.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="start">The start's lock, which the caller holds.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done, or <see langword="null"/> when the master has no account: every copy has one, so the dump never
    /// got in (the marker stays then).</returns>
    internal async Task<PlatformRestoreOutcome?> FinishAsync(PlatformRestoreMarker marker, MasterLock start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(marker);
        ArgumentNullException.ThrowIfNull(start);
        await start.EnsureHeldAsync(cancellationToken);
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        if (!await context.Users.AnyAsync(cancellationToken))
        {
            return null;
        }

        // First: a copy of a sign-in is the only part of this somebody may use without anybody's help.
        await context.RefreshTokenFamilies.ExecuteDeleteAsync(cancellationToken);
        foreach (var credentials in scope.ServiceProvider.GetServices<ICredentialCopies>())
        {
            await credentials.EndAsync(cancellationToken);
        }

        var erasures = await ledger.ReadAsync(cancellationToken);
        var erased = await accounts.EraseAgainAsync([.. erasures.Accounts], cancellationToken);
        var cancelled = new List<string>();
        var restore = marker.Restore.ToString("N", CultureInfo.InvariantCulture);
        if (!await context.AuditEntries.AnyAsync(e => e.Action == AuditActions.PlatformRestored && e.Details != null && e.Details.Contains(restore), cancellationToken))
        {
            cancelled = await CancelDeletionsAsync(context, marker, cancellationToken);
            context.AuditEntries.Add(new AuditEntry(timeProvider.GetUtcNow(), AuditActions.PlatformRestored, null, Actor, null, null, Describe(marker, cancelled, erased, erasures), null));
            await start.EnsureHeldAsync(cancellationToken);
            await master.SaveAsOwnerAsync(context, cancellationToken);
        }

        registry.Invalidate();
        await RemoveAsync(cancellationToken);
        return new PlatformRestoreOutcome(marker.BackupCreatedAt, marker.Aside, cancelled, erased, erasures.Exists, erasures.Refused);
    }

    /// <summary>
    /// The text of the restore's entry.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="cancelled">The organizations suspended again.</param>
    /// <param name="erased">How many accounts were erased again.</param>
    /// <param name="erasures">The record of the erasures.</param>
    /// <returns>The text.</returns>
    private static string Describe(PlatformRestoreMarker marker, List<string> cancelled, int erased, ErasureRecord erasures)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"Головну базу і файли платформи відновлено з резервної копії {marker.BackupId:N} від {marker.BackupCreatedAt.ToUniversalTime():O} (SHA-256 дампа {marker.DumpSha256}); відновлення {marker.Restore:N}; усі сеанси завершено; ");
        text += erasures.Exists
            ? string.Create(CultureInfo.InvariantCulture, $"повторно знеособлено облікових записів: {erased}")
            : "запису про знеособлення після резервної копії не знайдено";
        if (erasures.Refused > 0)
        {
            text += string.Create(CultureInfo.InvariantCulture, $" (рядків без дійсної печатки: {erasures.Refused})");
        }

        return cancelled.Count == 0 ? text : $"{text}; рішення про видалення скасовано: {string.Join(", ", cancelled)}";
    }

    /// <summary>
    /// Logs that a restore an ended process left is finished.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="backup">The backup.</param>
    /// <param name="marker">The marker found.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A restore of the platform from the backup {Backup} was interrupted before its end ({Marker}); it is finished now")]
    private static partial void LogFinishing(ILogger logger, Guid backup, string marker);

    /// <summary>
    /// Logs what the end of an interrupted restore did.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="cancelled">How many organizations were suspended again.</param>
    /// <param name="erased">How many accounts were erased again.</param>
    /// <param name="known">Whether the record of the erasures was there.</param>
    /// <param name="refused">How many of its lines were refused.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The restore of the platform is finished: every sign-in ended, {Cancelled} decided deletions of organizations cancelled, {Erased} accounts erased again (record of the erasures found: {Known}, lines refused: {Refused})")]
    private static partial void LogFinished(ILogger logger, int cancelled, int erased, bool known, int refused);

    /// <summary>
    /// What stops a start beside a marker and a master without tables (review R5-D01).
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <returns>The message.</returns>
    private string DescribeEmpty(PlatformRestoreMarker marker)
        => string.Create(CultureInfo.InvariantCulture, $"A restore of the platform from the backup {marker.BackupId:N} of {marker.BackupCreatedAt:u} is not finished ({Place}), and the master database {master.DatabaseName} holds no tables: the dump is not in it. Nothing was migrated — a migration would create empty tables, and the restore refuses a database that holds tables. Run the restore again with the same folder (restore platform FOLDER). Only if that backup is given up and a new cabinet begins here, remove the marker first (docs/ORGANIZATION-DATABASES.md).");

    /// <summary>
    /// What stops a start beside a marker that does not record that the dump went in and a master that holds tables
    /// (review R5-D06).
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <returns>The message.</returns>
    private string DescribeUnrecorded(PlatformRestoreMarker marker)
        => string.Create(CultureInfo.InvariantCulture, $"A restore of the platform from the backup {marker.BackupId:N} of {marker.BackupCreatedAt:u} is not finished ({Place}), and nothing records that its dump went into the master database {master.DatabaseName}, which holds tables. Nothing was changed. If the restore was cut off, run it again with the same folder (restore platform FOLDER): it finishes it. If no restore was under way here — the marker came with copied files, or the database is another one — remove the marker (docs/ORGANIZATION-DATABASES.md).");

    /// <summary>
    /// Suspends again the organizations the copy holds as being deleted (nothing is saved yet).
    /// </summary>
    /// <param name="context">The master database.</param>
    /// <param name="marker">The marker.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their codes.</returns>
    private async Task<List<string>> CancelDeletionsAsync(MasterDbContext context, PlatformRestoreMarker marker, CancellationToken cancellationToken)
    {
        var deleting = await context.Organizations.Where(static o => o.State == OrganizationState.Deleting).OrderBy(static o => o.Code).ToListAsync(cancellationToken);
        foreach (var organization in deleting)
        {
            organization.CancelDeletion();
            context.AuditEntries.Add(new AuditEntry(
                timeProvider.GetUtcNow(),
                AuditActions.OrganizationDeletionCancelled,
                null,
                Actor,
                nameof(Organization),
                organization.Id.ToString(),
                string.Create(CultureInfo.InvariantCulture, $"Рішення видалити організацію {organization.Code} «{organization.Name}» було в резервній копії платформи від {marker.BackupCreatedAt.ToUniversalTime():O} і не діє після відновлення: організацію призупинено, видалити її можна знову"),
                null));
        }

        return [.. deleting.Select(static o => o.Code)];
    }

    /// <summary>
    /// Opens the marker for reading.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The marker's bytes, or <see langword="null"/> when there is none.</returns>
    private async Task<Stream?> OpenAsync(CancellationToken cancellationToken)
    {
        if (stores?.Objects is { } objects)
        {
            return await objects.OpenReadAsync(MarkerObject, cancellationToken);
        }

        return IsPending() ? new FileStream(MarkerFile, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous) : null;
    }

    /// <summary>
    /// Removes the marker, its folder's entry made durable.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task RemoveAsync(CancellationToken cancellationToken)
    {
        if (stores?.Objects is { } objects)
        {
            await objects.RemoveAsync(MarkerObject, cancellationToken);
            return;
        }

        File.Delete(MarkerFile);
        DurableMoves.Sync(Path.GetDirectoryName(MarkerFile)!);
    }
}
