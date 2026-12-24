using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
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
public sealed partial class PlatformRestoreCompletion(
    MasterDatabase master,
    IServiceScopeFactory scopes,
    ErasureLedger ledger,
    AccountAnonymization accounts,
    OrganizationRegistry registry,
    IOptions<StorageOptions> storage,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<PlatformRestoreCompletion> logger)
{
    /// <summary>
    /// Who acts in the entries of a restore (<see cref="RestoredTrails"/> writes the same).
    /// </summary>
    private const string Actor = "restore";

    /// <summary>
    /// Gets the marker's path.
    /// </summary>
    internal string MarkerFile => StorageOptions.PlatformFolder(StorageOptions.RootOf(storage.Value, environment)) + OrganizationBackups.RestoringSuffix;

    /// <summary>
    /// Whether a restore of the platform is not finished.
    /// </summary>
    /// <returns>The result.</returns>
    public bool IsPending() => File.Exists(MarkerFile);

    /// <summary>
    /// Finishes a restore an ended process left, once the master is migrated and its application role prepared. A marker
    /// beside a master the dump never got into only goes: there is nothing of a copy in it.
    /// </summary>
    /// <param name="start">The start's lock, which the caller holds.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done, or <see langword="null"/> when nothing was left to finish.</returns>
    public async Task<PlatformRestoreOutcome?> SettleAsync(MasterLock start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);
        if (await ReadAsync(cancellationToken) is not { } marker)
        {
            return null;
        }

        LogFinishing(logger, marker.BackupId, MarkerFile);
        if (await FinishAsync(marker, start, cancellationToken) is { } outcome)
        {
            LogFinished(logger, outcome.DeletionsCancelled.Count, outcome.ErasedAgain, outcome.ErasuresKnown, outcome.ErasuresRefused);
            return outcome;
        }

        Remove();
        return null;
    }

    /// <summary>
    /// Reads the marker.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The marker, or <see langword="null"/> when no restore is left to finish.</returns>
    /// <exception cref="InvalidOperationException">When it does not read (it is written whole or not at all).</exception>
    internal async Task<PlatformRestoreMarker?> ReadAsync(CancellationToken cancellationToken)
    {
        if (!IsPending())
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PlatformRestoreMarker>(await File.ReadAllBytesAsync(MarkerFile, cancellationToken), BackupFolder.Json) ?? throw new JsonException("It is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The marker of an unfinished restore of the platform ({MarkerFile}) does not read. Drop the master database, remove the file and restore the platform again (docs/DEPLOYMENT.md).", exception);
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
        Remove();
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
    /// Removes the marker, its folder's entry made durable.
    /// </summary>
    private void Remove()
    {
        File.Delete(MarkerFile);
        DurableMoves.Sync(Path.GetDirectoryName(MarkerFile)!);
    }
}
