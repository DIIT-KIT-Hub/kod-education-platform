using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The chains of every trail (<see cref="AuditChain"/>): a trail's chain begins (its entries written before taken in,
/// a <see cref="AuditCheckpointKind.Genesis"/> checkpoint), is verified — from its newest checkpoint, or whole — and gets
/// a <see cref="AuditCheckpointKind.Periodic"/> checkpoint at its head when it is whole, every checkpoint copied outside
/// the database (<see cref="AuditAnchors"/>). A break is audited as <see cref="AuditActions.AuditChainBroken"/> in the
/// trail and in the platform's trail and logged as critical; <c>/health/ready</c> is degraded while the newest outcome of
/// a trail is a break (<see cref="CountBrokenAsync"/>: the newest by its number in the platform's chain, and only one whose
/// link carries the chain's key — a row somebody inserted, whatever its date, decides nothing: audit finding DB-09) or a
/// trail had no whole verification that came to its end for two intervals (<see cref="CountOverdue"/>). The operator verifies (<c>audit-verify</c>) and accepts a trail as
/// it is after a break (<c>audit-verify accept</c>).
/// </summary>
/// <param name="scopes">Creates the scopes of the audit entries.</param>
/// <param name="master">The master database's accounts.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="databases">The organizations' connection strings.</param>
/// <param name="schema">Tells whether an organization's database is ready.</param>
/// <param name="keys">The key of the chains.</param>
/// <param name="anchors">The checkpoints kept outside the databases.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed partial class AuditTrails(
    IServiceScopeFactory scopes,
    MasterDatabase master,
    OrganizationRegistry registry,
    OrganizationDatabases databases,
    OrganizationSchema schema,
    AuditChainKeys keys,
    AuditAnchors anchors,
    TimeProvider timeProvider,
    ILogger<AuditTrails> logger)
{
    /// <summary>
    /// The entity type of the audit entries about a trail's chain (the entity is the trail, <see cref="AuditChain.TrailOf"/>).
    /// </summary>
    public const string EntityType = "AuditTrail";

    /// <summary>
    /// After how long a whole verification that did not come to its end is tried again (at the next round after it).
    /// </summary>
    internal static readonly TimeSpan WholeRetryPause = TimeSpan.FromHours(1);

    /// <summary>
    /// The actions that tell a trail's state, newest first decides.
    /// </summary>
    private static readonly string[] Outcomes = [AuditActions.AuditChainBroken, AuditActions.AuditChainVerified, AuditActions.AuditChainAccepted];

    /// <summary>
    /// The trails this server found broken, each with the number of its newest outcome in the platform's chain then (0:
    /// none): the break counts until a later outcome says otherwise, even when its own entry is gone from the trail.
    /// </summary>
    private readonly ConcurrentDictionary<string, long> _broken = new(StringComparer.Ordinal);

    /// <summary>
    /// The trails the background work of this process verifies, each with the moment of its next whole verification and the
    /// one after which the lack of a finished one is told (review R5-C07). A restart of the process begins anew.
    /// </summary>
    private readonly ConcurrentDictionary<string, (DateTimeOffset NextAt, DateTimeOffset OverdueAt)> _whole = new(StringComparer.Ordinal);

    /// <summary>
    /// The trails this process verified whole from their beginning, with nothing found broken since
    /// (<see cref="IsFoundWhole"/>).
    /// </summary>
    private readonly ConcurrentDictionary<string, bool> _foundWhole = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether this process verified a trail whole since its start, down to the copies of the checkpoints outside the
    /// database, and found nothing broken since. A database an operator put back to an earlier moment lacks the newest of
    /// those checkpoints: until its trail is accepted, what its rows do not name may well be what was written after that
    /// moment, so nothing is deleted for the lack of a row (review R5-E02).
    /// </summary>
    /// <param name="organizationId">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <returns>The result.</returns>
    public bool IsFoundWhole(Guid? organizationId) => _foundWhole.ContainsKey(AuditChain.TrailOf(organizationId));

    /// <summary>
    /// Counts the trails whose newest outcome is a break (the readiness check).
    /// </summary>
    /// <param name="context">The master context.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of broken trails.</returns>
    public async Task<int> CountBrokenAsync(MasterDbContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var outcomes = await ReadOutcomesAsync(context, null, cancellationToken);
        return outcomes.Where(static o => o.Value.Action == AuditActions.AuditChainBroken).Select(static o => o.Key)
            .Union(_broken.Where(b => !outcomes.TryGetValue(b.Key, out var newest) || newest.Sequence <= b.Value).Select(static b => b.Key), StringComparer.Ordinal)
            .Count();
    }

    /// <summary>
    /// Counts the trails whose whole verification has not come to its end for two intervals (the readiness check, review
    /// R5-C07): each attempt failed or ran past its limit, so a change of an old entry would go unseen. Only the process
    /// whose background work verifies (<see cref="VerifyDueAsync"/>) knows of any; the others count none.
    /// </summary>
    /// <returns>The number of trails.</returns>
    public int CountOverdue()
    {
        var now = timeProvider.GetUtcNow();
        return _whole.Count(w => now > w.Value.OverdueAt);
    }

    /// <summary>
    /// A round of the background work: every trail (the platform's and that of every ready organization) is verified from its
    /// newest checkpoint, and whole when its own whole verification is due — the first time, and an interval after the last
    /// one that came to its end (review R5-C07: one that was cut off moved the moment for every trail as if it had been
    /// made). One that did not come to its end is tried again after <see cref="WholeRetryPause"/>, and the trail is verified from
    /// its newest checkpoint meanwhile, so what was written since is still sealed.
    /// </summary>
    /// <param name="interval">How often a trail is verified whole (<see cref="AuditChainOptions.VerificationInterval"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task VerifyDueAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        HashSet<string> visited = new(StringComparer.Ordinal) { AuditChain.PlatformTrail };
        await VerifyOneDueAsync(null, interval, cancellationToken);
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            if (organization.IsActive && schema.IsReady(organization))
            {
                visited.Add(AuditChain.TrailOf(organization.Id));
                await VerifyOneDueAsync(organization, interval, cancellationToken);
            }
        }

        // A suspended, deleted or unprepared organization is not verified: nothing of it is overdue, and it begins with a
        // whole verification when it comes back.
        foreach (var gone in _whole.Keys.Where(trail => !visited.Contains(trail)).ToList())
        {
            _whole.TryRemove(gone, out _);
            _foundWhole.TryRemove(gone, out _);
        }
    }

    /// <summary>
    /// Begins the chain of every trail that has none (the start, before the requests: the entries written before the
    /// chain — those of an earlier version too — are taken in by their moments). An organization whose database fails is
    /// logged and left to its first verification.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task BeginAllAsync(CancellationToken cancellationToken)
    {
        await BeginInAsync(null, cancellationToken);
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            if (organization.IsActive && schema.IsReady(organization))
            {
                await TryBeginAsync(organization, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Begins the chain of an organization's trail when it has none: at a start, and as an organization is created, before
    /// anything is written there (review R5-C07: until the first round of the verification its entries had no links). One
    /// that cannot begin now is logged and begins with its first verification, so it fails neither.
    /// </summary>
    /// <param name="organization">The organization (its database is migrated).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task TryBeginAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        try
        {
            await BeginInAsync(organization, cancellationToken);
        }
        catch (Exception exception) when (IsPassing(exception))
        {
            LogUnverified(logger, organization.Code, exception);
        }
    }

    /// <summary>
    /// Verifies a trail: begins its chain when it has none, verifies it, seals its head when it is whole, copies its
    /// checkpoints outside the database and records the outcome.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="full">Whether to verify whole.</param>
    /// <param name="byOperator">Whether the operator asked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the verification found.</returns>
    public async Task<AuditChainReport> VerifyAsync(Organization? organization, bool full, bool byOperator, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(cancellationToken);
        var trail = AuditChain.TrailOf(organization?.Id);
        var name = NameOf(organization);
        await using var connection = new NpgsqlConnection(ConnectionStringOf(organization));
        await connection.OpenAsync(cancellationToken);
        var book = await BeginIfNewAsync(connection, key, trail, name, cancellationToken);

        var report = await AuditChain.VerifyAsync(connection, key, trail, book, full, cancellationToken);
        Remember(trail, full, report.IsWhole);
        if (report.IsWhole)
        {
            await SealAsync(connection, key, trail, report, cancellationToken);
        }

        // The copies a server could not write (a crash between the commit and the file, the folder lost) are written now. A
        // damaged file gets none (review R5-C01: it held them, unread, and grew by all of them at every verification): it
        // stays as it was found until the operator's acceptance sets it aside.
        var missing = report.Sealed.Where(c => !report.Anchored.Contains(c.Id)).ToList();
        if (book.Damaged is null && anchors.Append(trail, missing) is > 0 and var restored)
        {
            var file = anchors.FileOf(trail, key.Id);
            LogAnchorsRestored(logger, name, restored, file);
        }

        await RecordAsync(organization, trail, report, byOperator, cancellationToken);
        return report;
    }

    /// <summary>
    /// Accepts a trail as it is after a break (the operator's <c>audit-verify accept</c>), as the database's owner: the
    /// links of numbers no chain reaches are set aside (<see cref="AuditChain.QuarantineAsync"/>), the entries outside the
    /// chain are taken in, an <see cref="AuditCheckpointKind.Accepted"/> checkpoint seals its head, and the verification starts
    /// there. What happened before stays as it is — the breaks found were audited, and the archives keep their copies. A
    /// damaged file of the copies outside the database is set aside, never deleted, and a new one begins with the
    /// acceptance (review R5-C01); a crash before that leaves the trail broken, and the operator accepts it again.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The breaks found before, how many entries were taken in, how many links were set aside, and where the
    /// damaged file of the copies outside the database is now, if it was damaged.</returns>
    public async Task<(AuditChainReport Before, long Adopted, long Quarantined, string? DamagedCopies)> AcceptAsync(Organization? organization, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(cancellationToken);
        var trail = AuditChain.TrailOf(organization?.Id);
        var name = NameOf(organization);
        await using var connection = new NpgsqlConnection(organization is null ? master.OwnerConnectionString : databases.OwnerConnectionStringOf(organization));
        await connection.OpenAsync(cancellationToken);
        var book = anchors.Read(trail, key.Id);
        var before = await AuditChain.VerifyAsync(connection, key, trail, book, full: true, cancellationToken);
        AuditCheckpoint accepted;
        long adopted;
        long quarantined;
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            quarantined = await AuditChain.QuarantineAsync(connection, transaction, key, trail, timeProvider.GetUtcNow(), cancellationToken);
            var (count, sequence, hash) = await AuditChain.AdoptAsync(connection, transaction, key, trail, cancellationToken);
            accepted = await AuditChain.WriteCheckpointAsync(connection, transaction, key, trail, AuditCheckpointKind.Accepted, sequence, hash, timeProvider.GetUtcNow(), cancellationToken);
            adopted = count;
            await transaction.CommitAsync(cancellationToken);
        }

        var aside = book.Damaged is null ? null : anchors.SetAside(trail, key.Id, accepted.Id);
        anchors.Append(trail, [accepted]);
        var details = before.IsWhole
            ? string.Create(CultureInfo.InvariantCulture, $"Журнал аудиту прийнято як є: ланцюжок був цілим, узято записів поза ним: {adopted}; перевірка починається з ланки {accepted.Sequence}")
            : string.Create(CultureInfo.InvariantCulture, $"Журнал аудиту прийнято як є після порушень ({before.BreakCount}): {before.Describe()}. Узято записів поза ланцюжком: {adopted}; перевірка починається з ланки {accepted.Sequence}");
        if (quarantined > 0)
        {
            details += string.Create(CultureInfo.InvariantCulture, $". Ланок із недосяжними номерами перенесено до карантину: {quarantined}");
        }

        if (aside is not null)
        {
            // First: the list of the breaks is what a cut of long details takes.
            details = $"Пошкоджений файл копій контрольних точок відкладено: {Path.GetFileName(aside)}. {details}";
            LogCopiesSetAside(logger, name, aside);
        }

        await WriteAsync(organization, AuditActions.AuditChainAccepted, trail, details, cancellationToken);
        _broken.TryRemove(trail, out _);
        LogAccepted(logger, name, adopted, accepted.Sequence, quarantined);
        return (before, adopted, quarantined, aside);
    }

    /// <summary>
    /// Readies a trail for the operator's archive: begins its chain when it has none and verifies it whole.
    /// </summary>
    /// <param name="connectionString">The connection of the archive (the database's owner).</param>
    /// <param name="trail">The trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key the archive seals its checkpoint with.</returns>
    /// <exception cref="InvalidOperationException">When the chain is broken: nothing is archived.</exception>
    internal async Task<AuditChainKey> PrepareArchiveAsync(string connectionString, string trail, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(cancellationToken);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        var book = await BeginIfNewAsync(connection, key, trail, trail, cancellationToken);
        var report = await AuditChain.VerifyAsync(connection, key, trail, book, full: true, cancellationToken);
        if (!report.IsWhole)
        {
            LogBroken(logger, trail, report.BreakCount, report.Describe());
            throw new InvalidOperationException($"The chain of the audit trail is broken, nothing was archived ({report.BreakCount} breaks): {report.Describe()}. Run audit-verify, and accept the trail (audit-verify accept) once the breaks are explained.");
        }

        if (report.Sealed.Where(c => !report.Anchored.Contains(c.Id)).ToList() is { Count: > 0 } missing)
        {
            anchors.Append(trail, missing);
        }

        return key;
    }

    /// <summary>
    /// Copies a checkpoint the archive wrote outside the database.
    /// </summary>
    /// <param name="trail">The trail.</param>
    /// <param name="checkpoint">The checkpoint (committed).</param>
    internal void Anchor(string trail, AuditCheckpoint checkpoint) => anchors.Append(trail, [checkpoint]);

    /// <summary>
    /// Remembers what a verification found of a trail (<see cref="IsFoundWhole"/>): one from the newest checkpoint alone
    /// takes the trust away, and never gives it.
    /// </summary>
    /// <param name="trail">The trail.</param>
    /// <param name="full">Whether it was verified whole.</param>
    /// <param name="isWhole">Whether nothing was broken.</param>
    internal void Remember(string trail, bool full, bool isWhole)
    {
        if (!isWhole)
        {
            _foundWhole.TryRemove(trail, out _);
        }
        else if (full)
        {
            _foundWhole[trail] = true;
        }
    }

    /// <summary>
    /// The name of a trail in the log and the operator's answers.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <returns>The organization's code, or <see cref="AuditChain.PlatformTrail"/>.</returns>
    private static string NameOf(Organization? organization) => organization?.Code ?? AuditChain.PlatformTrail;

    /// <summary>
    /// Whether a failure is of one trail's database or files: it is logged, and the other trails go on.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>The result.</returns>
    private static bool IsPassing(Exception exception)
        => exception is NpgsqlException or InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException;

    /// <summary>
    /// Logs a trail whose chain began.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="trail">The trail.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The chain of the audit trail {Trail} began")]
    private static partial void LogBegun(ILogger logger, string trail);

    /// <summary>
    /// Logs a broken chain.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="count">The number of breaks.</param>
    /// <param name="breaks">What they are.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The chain of the audit trail {Trail} is broken ({Count} breaks): {Breaks}")]
    private static partial void LogBroken(ILogger logger, string trail, int count, string breaks);

    /// <summary>
    /// Logs a trail the operator accepted.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="adopted">The entries taken in.</param>
    /// <param name="sequence">The link the verification starts at.</param>
    /// <param name="quarantined">The links set aside.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit trail {Trail} was accepted as it is: {Adopted} entries taken into the chain, the verification starts at link {Sequence}; {Quarantined} links set aside")]
    private static partial void LogAccepted(ILogger logger, string trail, long adopted, long sequence, long quarantined);

    /// <summary>
    /// Logs copies of checkpoints written again because the file outside the database lacked them.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="count">The number of checkpoints.</param>
    /// <param name="file">The file.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The copies of {Count} checkpoints of the audit trail {Trail} were missing outside the database and were written again to {File}: a server stopped before it wrote them, or the file was shortened, lost or moved")]
    private static partial void LogAnchorsRestored(ILogger logger, string trail, int count, string file);

    /// <summary>
    /// Logs a damaged file of the copies of a trail's checkpoints the operator's acceptance set aside.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="file">Where it is now.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The damaged copies of the checkpoints of the audit trail {Trail} were set aside in {File} as the operator accepted the trail; a new file begins with the acceptance")]
    private static partial void LogCopiesSetAside(ILogger logger, string trail, string file);

    /// <summary>
    /// Logs a trail that could not be verified.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="trail">The organization's code, or <c>platform</c>.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit trail {Trail} could not be verified")]
    private static partial void LogUnverified(ILogger logger, string trail, Exception exception);

    /// <summary>
    /// The connection string of a trail's database (its application role, which may read the trail and add to it).
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the master.</param>
    /// <returns>The connection string.</returns>
    private string ConnectionStringOf(Organization? organization)
        => organization is null ? master.ApplicationConnectionString : databases.ConnectionStringOf(organization);

    /// <summary>
    /// Verifies one trail; one that cannot be read — the platform's too — never keeps the others from being verified.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="full">Whether to verify whole.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the verification came to its end, whatever it found; one that did not is logged.</returns>
    private async Task<bool> TryVerifyAsync(Organization? organization, bool full, CancellationToken cancellationToken)
    {
        try
        {
            await VerifyAsync(organization, full, byOperator: false, cancellationToken);
            return true;
        }
        catch (Exception exception) when (IsPassing(exception))
        {
            LogUnverified(logger, NameOf(organization), exception);
            return false;
        }
    }

    /// <summary>
    /// Verifies one trail in a round of the background work: whole when that is due, else from its newest checkpoint.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="interval">How often a trail is verified whole.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task VerifyOneDueAsync(Organization? organization, TimeSpan interval, CancellationToken cancellationToken)
    {
        var trail = AuditChain.TrailOf(organization?.Id);
        var now = timeProvider.GetUtcNow();
        var (nextAt, overdueAt) = _whole.GetOrAdd(trail, (now, now + interval + interval));
        if (now >= nextAt)
        {
            if (await TryVerifyAsync(organization, full: true, cancellationToken))
            {
                // Whole or broken: the chain was read to its end, and a break has an alert of its own.
                _whole[trail] = (now + interval, now + interval + interval);
                return;
            }

            _whole[trail] = (now + WholeRetryPause, overdueAt);
        }

        await TryVerifyAsync(organization, full: false, cancellationToken);
    }

    /// <summary>
    /// Begins one trail's chain when it has none.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task BeginInAsync(Organization? organization, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(cancellationToken);
        await using var connection = new NpgsqlConnection(ConnectionStringOf(organization));
        await connection.OpenAsync(cancellationToken);
        await BeginIfNewAsync(connection, key, AuditChain.TrailOf(organization?.Id), NameOf(organization), cancellationToken);
    }

    /// <summary>
    /// Begins a trail's chain when nothing shows it began — no checkpoint kept outside the database (a trail whose copies
    /// exist but whose checkpoints are gone is a break for the verification, never a new beginning) — and copies its
    /// checkpoints outside.
    /// </summary>
    /// <param name="connection">An open connection to the trail's database.</param>
    /// <param name="key">The key.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="name">The trail's name in the log.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The checkpoints kept outside the database, read again.</returns>
    private async Task<AuditAnchorBook> BeginIfNewAsync(NpgsqlConnection connection, AuditChainKey key, string trail, string name, CancellationToken cancellationToken)
    {
        var book = anchors.Read(trail, key.Id);
        if (book.Any || await BeginAsync(connection, key, trail, cancellationToken) is not { } begun)
        {
            return book;
        }

        anchors.Append(trail, begun);
        LogBegun(logger, name);
        return anchors.Read(trail, key.Id);
    }

    /// <summary>
    /// Begins a trail's chain when it has no checkpoint: the beginning is sealed, the entries written before the chain
    /// (and those its first writers chained meanwhile) taken in, and their head sealed.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="key">The key.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The checkpoints written, or <see langword="null"/> when the trail has its checkpoints already.</returns>
    private async Task<List<AuditCheckpoint>?> BeginAsync(NpgsqlConnection connection, AuditChainKey key, string trail, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await AuditChain.LockAsync(connection, transaction, cancellationToken);
        await using (var any = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM audit_checkpoints)", connection, transaction))
        {
            if (await any.ExecuteScalarAsync(cancellationToken) is true)
            {
                return null;
            }
        }

        var now = timeProvider.GetUtcNow();
        List<AuditCheckpoint> written = [await AuditChain.WriteCheckpointAsync(connection, transaction, key, trail, AuditCheckpointKind.Genesis, 0, AuditChain.Beginning, now, cancellationToken)];
        var (_, sequence, hash) = await AuditChain.AdoptAsync(connection, transaction, key, trail, cancellationToken);
        if (sequence > 0)
        {
            written.Add(await AuditChain.WriteCheckpointAsync(connection, transaction, key, trail, AuditCheckpointKind.Periodic, sequence, hash, now, cancellationToken));
        }

        await transaction.CommitAsync(cancellationToken);
        return written;
    }

    /// <summary>
    /// Seals the head of a whole chain when no checkpoint names it yet, and copies the checkpoint outside.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="key">The key.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="report">The verification's report (its head).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SealAsync(NpgsqlConnection connection, AuditChainKey key, string trail, AuditChainReport report, CancellationToken cancellationToken)
    {
        if (report.HeadSequence == 0 || report.Sealed.Any(c => c.Sequence >= report.HeadSequence))
        {
            return;
        }

        var checkpoint = await AuditChain.WriteCheckpointAsync(connection, null, key, trail, AuditCheckpointKind.Periodic, report.HeadSequence, report.HeadHash, timeProvider.GetUtcNow(), cancellationToken);
        anchors.Append(trail, [checkpoint]);
        report.Sealed = [.. report.Sealed, checkpoint];
        report.Anchored = new HashSet<Guid>(report.Anchored) { checkpoint.Id };
    }

    /// <summary>
    /// Records a verification's outcome: a break always in the log, and in the trails when it is new; a whole chain when
    /// the operator asked or the trail was broken.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="report">The report.</param>
    /// <param name="byOperator">Whether the operator asked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task RecordAsync(Organization? organization, string trail, AuditChainReport report, bool byOperator, CancellationToken cancellationToken)
    {
        var name = NameOf(organization);
        string? last;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var outcomes = await ReadOutcomesAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), trail, cancellationToken);
            var known = outcomes.TryGetValue(trail, out var newest);
            last = known ? newest.Action : null;
            if (!report.IsWhole)
            {
                _broken[trail] = known ? newest.Sequence : 0;
            }
        }

        if (!report.IsWhole)
        {
            LogBroken(logger, name, report.BreakCount, report.Describe());
            if (byOperator || last != AuditActions.AuditChainBroken)
            {
                await WriteAsync(organization, AuditActions.AuditChainBroken, trail, $"Ланцюжок журналу аудиту порушено ({report.BreakCount}): {report.Describe()}", cancellationToken);
            }

            return;
        }

        if (byOperator || last == AuditActions.AuditChainBroken)
        {
            var details = string.Create(CultureInfo.InvariantCulture, $"Ланцюжок журналу аудиту цілий: перевірено ланок {report.Checked} (з ланки {report.Start} до {report.HeadSequence}){(report.Full ? ", від початку" : string.Empty)}");
            await WriteAsync(organization, AuditActions.AuditChainVerified, trail, details, cancellationToken);
        }

        _broken.TryRemove(trail, out _);
    }

    /// <summary>
    /// The newest outcome of each trail by its number in the platform's chain. The link of an outcome must be the
    /// key's over the entry as it is now: one outside the chain is left out (the verification reports it), and one whose
    /// link does not match counts only when it says the trail is broken (its link or itself was changed) — nothing without
    /// the key makes a broken trail look whole.
    /// </summary>
    /// <param name="context">The master context.</param>
    /// <param name="trail">The trail, or <see langword="null"/> for every trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcomes with their numbers, by trail.</returns>
    private async Task<Dictionary<string, (string Action, long Sequence)>> ReadOutcomesAsync(MasterDbContext context, string? trail, CancellationToken cancellationToken)
    {
        var key = (await keys.GetAsync(cancellationToken)).LinksOf(AuditChain.PlatformTrail);
        Dictionary<string, (string Action, long Sequence)> outcomes = new(StringComparer.Ordinal);
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = new NpgsqlCommand(
                $"""
                SELECT l.sequence, l.hash,
                       coalesce(p.hash, (SELECT c.hash FROM audit_checkpoints c WHERE c.sequence = l.sequence - 1 AND c.kind IN ('Archive', 'Accepted') ORDER BY c.created_at DESC LIMIT 1)),
                       {AuditChain.Columns}
                FROM audit_entries a
                JOIN audit_links l ON l.entry_id = a.id
                LEFT JOIN audit_links p ON p.sequence = l.sequence - 1
                WHERE a.entity_type = @type AND a.action = ANY(@outcomes) AND (@trail IS NULL OR a.entity_id = @trail)
                ORDER BY l.sequence DESC
                """,
                (NpgsqlConnection)context.Database.GetDbConnection());
            command.Parameters.AddWithValue("type", EntityType);
            command.Parameters.AddWithValue("outcomes", Outcomes);
            command.Parameters.Add(new NpgsqlParameter("trail", NpgsqlDbType.Text) { Value = (object?)trail ?? DBNull.Value });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var (sequence, row) = (reader.GetInt64(0), AuditChain.ReadRow(reader, 3));
                if (row.EntityId is not { } about || outcomes.ContainsKey(about))
                {
                    continue;
                }

                var previous = await reader.IsDBNullAsync(2, cancellationToken) ? AuditChain.Beginning : reader.GetFieldValue<byte[]>(2);
                if (row.Action == AuditActions.AuditChainBroken
                    || CryptographicOperations.FixedTimeEquals(AuditChain.LinkHash(key, sequence, previous, row), reader.GetFieldValue<byte[]>(1)))
                {
                    outcomes[about] = (row.Action, sequence);
                }
            }
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }

        return outcomes;
    }

    /// <summary>
    /// Writes an entry about a trail's chain: into the organization's trail and the platform's (a copy naming the
    /// organization), or the platform's alone.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="action">The action.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="details">The details.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task WriteAsync(Organization? organization, string action, string trail, string details, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(timeProvider.GetUtcNow(), action, null, null, EntityType, trail, details, null);
        if (organization is not null)
        {
            await OrganizationScopes.RunAsServerAsync(scopes, organization, async services =>
            {
                var own = services.GetRequiredService<OrganizationDbContext>();
                own.AuditEntries.Add(entry);
                await own.SaveChangesAsync(cancellationToken);
            });
        }

        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        context.AuditEntries.Add(organization is null ? entry : entry.CopyFor(organization.Code));
        await context.SaveChangesAsync(cancellationToken);
    }
}
