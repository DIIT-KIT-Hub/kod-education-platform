using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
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
/// a trail is a break (<see cref="CountBrokenAsync"/>). The operator verifies (<c>audit-verify</c>) and accepts a trail as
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
    /// The actions that tell a trail's state, newest first decides.
    /// </summary>
    private static readonly string[] Outcomes = [AuditActions.AuditChainBroken, AuditActions.AuditChainVerified, AuditActions.AuditChainAccepted];

    /// <summary>
    /// Counts the trails whose newest outcome is a break (the readiness check).
    /// </summary>
    /// <param name="context">The master context.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of broken trails.</returns>
    public static async Task<int> CountBrokenAsync(MasterDbContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return await context.AuditEntries.AsNoTracking()
            .Where(e => e.EntityType == EntityType && Outcomes.Contains(e.Action))
            .GroupBy(static e => e.EntityId)
            .Select(static g => g.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id).Select(static e => e.Action).First())
            .CountAsync(static action => action == AuditActions.AuditChainBroken, cancellationToken);
    }

    /// <summary>
    /// Verifies every trail (the platform's and that of every ready organization) and seals the head of every whole one.
    /// </summary>
    /// <param name="full">Whether to verify whole.</param>
    /// <param name="byOperator">Whether the operator asked (a whole chain is then audited too).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reports, the platform's first; an organization that could not be verified has none.</returns>
    public async Task<IReadOnlyList<(string Name, AuditChainReport? Report)>> VerifyAllAsync(bool full, bool byOperator, CancellationToken cancellationToken)
    {
        List<(string, AuditChainReport?)> reports = [(AuditChain.PlatformTrail, await VerifyAsync(null, full, byOperator, cancellationToken))];
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            if (!organization.IsActive || !schema.IsReady(organization))
            {
                continue;
            }

            try
            {
                reports.Add((organization.Code, await VerifyAsync(organization, full, byOperator, cancellationToken)));
            }
            catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
            {
                LogUnverified(logger, organization.Code, exception);
                reports.Add((organization.Code, null));
            }
        }

        return reports;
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
        var key = await keys.GetAsync(cancellationToken);
        await BeginInAsync(null, key, cancellationToken);
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            if (!organization.IsActive || !schema.IsReady(organization))
            {
                continue;
            }

            try
            {
                await BeginInAsync(organization, key, cancellationToken);
            }
            catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
            {
                LogUnverified(logger, organization.Code, exception);
            }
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
        if (report.IsWhole)
        {
            await SealAsync(connection, key, trail, report, cancellationToken);
        }

        // The copies a server could not write (a crash between the commit and the file, the folder lost) are written now.
        var missing = report.Sealed.Where(c => !report.Anchored.Contains(c.Id)).ToList();
        if (missing.Count > 0)
        {
            if (book.Checkpoints.Count == 0 && missing.Count > 1)
            {
                var file = anchors.FileOf(trail, key.Id);
                LogAnchorsRestored(logger, name, missing.Count, file);
            }

            anchors.Append(trail, missing);
        }

        await RecordAsync(organization, trail, report, byOperator, cancellationToken);
        return report;
    }

    /// <summary>
    /// Accepts a trail as it is after a break (the operator's <c>audit-verify accept</c>): the entries outside the chain
    /// are taken in, an <see cref="AuditCheckpointKind.Accepted"/> checkpoint seals its head, and the verification starts
    /// there. What happened before stays as it is — the breaks found were audited, and the archives keep their copies.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The breaks found before, and how many entries were taken in.</returns>
    public async Task<(AuditChainReport Before, long Adopted)> AcceptAsync(Organization? organization, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(cancellationToken);
        var trail = AuditChain.TrailOf(organization?.Id);
        var name = NameOf(organization);
        await using var connection = new NpgsqlConnection(ConnectionStringOf(organization));
        await connection.OpenAsync(cancellationToken);
        var before = await AuditChain.VerifyAsync(connection, key, trail, anchors.Read(trail, key.Id), full: true, cancellationToken);
        AuditCheckpoint accepted;
        long adopted;
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            var (count, sequence, hash) = await AuditChain.AdoptAsync(connection, transaction, key, trail, cancellationToken);
            accepted = await AuditChain.WriteCheckpointAsync(connection, transaction, key, trail, AuditCheckpointKind.Accepted, sequence, hash, timeProvider.GetUtcNow(), cancellationToken);
            adopted = count;
            await transaction.CommitAsync(cancellationToken);
        }

        anchors.Append(trail, [accepted]);
        var details = before.IsWhole
            ? string.Create(CultureInfo.InvariantCulture, $"Журнал аудиту прийнято як є: ланцюжок був цілим, узято записів поза ним: {adopted}; перевірка починається з ланки {accepted.Sequence}")
            : string.Create(CultureInfo.InvariantCulture, $"Журнал аудиту прийнято як є після порушень ({before.BreakCount}): {before.Describe()}. Узято записів поза ланцюжком: {adopted}; перевірка починається з ланки {accepted.Sequence}");
        await WriteAsync(organization, AuditActions.AuditChainAccepted, trail, details, cancellationToken);
        LogAccepted(logger, name, adopted, accepted.Sequence);
        return (before, adopted);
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
    /// The name of a trail in the log and the operator's answers.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <returns>The organization's code, or <see cref="AuditChain.PlatformTrail"/>.</returns>
    private static string NameOf(Organization? organization) => organization?.Code ?? AuditChain.PlatformTrail;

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
    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit trail {Trail} was accepted as it is: {Adopted} entries taken into the chain, the verification starts at link {Sequence}")]
    private static partial void LogAccepted(ILogger logger, string trail, long adopted, long sequence);

    /// <summary>
    /// Logs copies of checkpoints written again because the file outside the database lacked them.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="count">The number of checkpoints.</param>
    /// <param name="file">The file.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The copies of {Count} checkpoints of the audit trail {Trail} were missing outside the database and were written again to {File}: the folder was lost or moved")]
    private static partial void LogAnchorsRestored(ILogger logger, string trail, int count, string file);

    /// <summary>
    /// Logs an organization whose trail could not be verified.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="organization">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit trail of the organization {Organization} could not be verified")]
    private static partial void LogUnverified(ILogger logger, string organization, Exception exception);

    /// <summary>
    /// The connection string of a trail's database (its application role, which may read the trail and add to it).
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the master.</param>
    /// <returns>The connection string.</returns>
    private string ConnectionStringOf(Organization? organization)
        => organization is null ? master.ApplicationConnectionString : databases.ConnectionStringOf(organization);

    /// <summary>
    /// Begins one trail's chain when it has none.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task BeginInAsync(Organization? organization, AuditChainKey key, CancellationToken cancellationToken)
    {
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
            last = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking()
                .Where(e => e.EntityType == EntityType && e.EntityId == trail && Outcomes.Contains(e.Action))
                .OrderByDescending(static e => e.OccurredAt).ThenByDescending(static e => e.Id)
                .Select(static e => e.Action)
                .FirstOrDefaultAsync(cancellationToken);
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
