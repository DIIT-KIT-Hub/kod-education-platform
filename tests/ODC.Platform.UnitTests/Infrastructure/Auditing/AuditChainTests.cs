using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.UnitTests.Infrastructure.Auditing;

/// <summary>
/// The keyed chain of an audit trail on PostgreSQL: every entry is linked in the save that writes it, writers of one
/// trail take their numbers one after another, and the verification finds an entry changed, removed, moved or written
/// past the chain, a link forged, a tail cut off, a checkpoint forged or removed — what the owner of the database or a
/// superuser could do past the trigger (the tests change the rows as such an account, with no trigger in place) — while
/// the operator's archive keeps the chain verifiable.
/// </summary>
/// <param name="database">The test databases of the class (the master's trail is the one chained).</param>
public sealed class AuditChainTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The moment before which the archive takes the entries.
    /// </summary>
    private static readonly DateTimeOffset Cut = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The folder of the anchors and archives.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The chain's key.
    /// </summary>
    private readonly AuditChainKey _key = new(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _time = new(Now);

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the trail of the tests.
    /// </summary>
    private static string Trail => AuditChain.PlatformTrail;

    /// <summary>
    /// Gets the checkpoints kept outside the database.
    /// </summary>
    private AuditAnchors Anchors => new(Path.Combine(_folder.Path, "chain"));

    /// <inheritdoc />
    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Entries_are_linked_in_the_save_that_writes_them_and_the_chain_verifies_whole()
    {
        await PrepareAsync();
        var first = await WriteAsync(3);
        var second = await WriteAsync(2);

        Assert.Equal([.. first, .. second], await LinkedEntriesAsync());
        var report = await VerifyAsync();
        Assert.True(report.IsWhole, report.Describe());
        Assert.Equal(5, report.HeadSequence);
        Assert.Equal(5, report.Checked);
    }

    [Fact]
    public async Task A_verification_has_a_time_limit_of_its_own_and_leaves_the_sessions_alone()
    {
        // The application role ends a statement after two minutes: whole reads of a large trail never finished.
        await PrepareAsync();
        await WriteAsync(2);
        await using var connection = Connection();
        await connection.OpenAsync(Token);
        await RunAsync(connection, "SET statement_timeout = '2min'");

        var report = await AuditChain.VerifyAsync(connection, _key, Trail, Anchors.Read(Trail, _key.Id), full: true, Token);

        Assert.True(report.IsWhole, report.Describe());
        await using var command = new NpgsqlCommand("SHOW statement_timeout", connection);
        Assert.Equal("2min", await command.ExecuteScalarAsync(Token));
    }

    [Fact]
    public async Task Entries_written_before_the_chain_began_are_taken_in_by_their_moments()
    {
        // Nothing is linked before the beginning, so the entries of an earlier version come first and the archive can take
        // them: an entry written later with an older moment goes before the newer ones.
        await PrepareAsync(begin: false);
        var newer = await WriteAsync(2);
        var older = await WriteAsync(1, at: Now.AddYears(-1));
        Assert.Empty(await LinkedEntriesAsync());

        await BeginAsync();

        Assert.Equal([.. older, .. newer], await LinkedEntriesAsync());
        var after = await WriteAsync(1);
        Assert.Equal([.. older, .. newer, .. after], await LinkedEntriesAsync());
        Assert.True((await VerifyAsync()).IsWhole);
    }

    [Fact]
    public async Task A_changed_entry_breaks_its_link_only()
    {
        await PrepareAsync();
        var ids = await WriteAsync(4);

        await ExecuteAsync($"UPDATE audit_entries SET details = 'Підмінено' WHERE id = '{ids[2]}'");

        var report = await VerifyAsync();
        Assert.Equal(1, report.BreakCount);
        Assert.Contains("does not match link 3", Assert.Single(report.Breaks), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_removed_entry_is_found_by_its_link()
    {
        await PrepareAsync();
        var ids = await WriteAsync(4);

        await ExecuteAsync($"DELETE FROM audit_entries WHERE id = '{ids[1]}'");

        var report = await VerifyAsync();
        Assert.Contains("of link 2 is missing", Assert.Single(report.Breaks), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_removed_with_its_link_leaves_a_gap()
    {
        await PrepareAsync();
        var ids = await WriteAsync(4);

        await ExecuteAsync($"DELETE FROM audit_links WHERE sequence = 2; DELETE FROM audit_entries WHERE id = '{ids[1]}'");

        var report = await VerifyAsync();
        Assert.False(report.IsWhole);
        Assert.Contains(report.Breaks, b => b.Contains("links 2–2 are missing", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Entries_moved_in_the_chain_are_found()
    {
        await PrepareAsync();
        var ids = await WriteAsync(4);

        await ExecuteAsync(
            $"""
            UPDATE audit_links SET entry_id = gen_random_uuid() WHERE sequence IN (2, 3);
            UPDATE audit_links SET entry_id = '{ids[2]}' WHERE sequence = 2;
            UPDATE audit_links SET entry_id = '{ids[1]}' WHERE sequence = 3;
            """);

        var report = await VerifyAsync();
        Assert.Equal(2, report.BreakCount);
        Assert.Contains(report.Breaks, b => b.Contains("does not match link 2", StringComparison.Ordinal));
        Assert.Contains(report.Breaks, b => b.Contains("does not match link 3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_link_forged_without_the_key_is_found()
    {
        await PrepareAsync();
        await WriteAsync(3);
        var forged = Entry(Now.AddMinutes(-1));
        await using (var plain = new MasterDbContext(database.MasterOptions))
        {
            plain.AuditEntries.Add(forged);
            await plain.SaveChangesAsync(Token);
        }

        await ExecuteAsync($"INSERT INTO audit_links (sequence, entry_id, hash) VALUES (4, '{forged.Id}', '\\x{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))}')");

        var report = await VerifyAsync();
        Assert.Contains("does not match link 4", Assert.Single(report.Breaks), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chain_written_with_another_key_does_not_verify()
    {
        await PrepareAsync();
        await WriteAsync(3, new AuditChainKey(RandomNumberGenerator.GetBytes(32)));

        var report = await VerifyAsync();

        Assert.Equal(3, report.BreakCount);
    }

    [Fact]
    public async Task An_entry_written_past_the_chain_is_found_once_the_chain_began()
    {
        await PrepareAsync();
        await WriteAsync(2);
        await using (var plain = new MasterDbContext(database.MasterOptions))
        {
            plain.AuditEntries.Add(Entry(Now.AddDays(-30)));
            await plain.SaveChangesAsync(Token);
        }

        Assert.True((await VerifyAsync(full: false)).IsWhole);
        var report = await VerifyAsync();
        Assert.Equal(1, report.Unchained);
        Assert.Contains("outside the chain", Assert.Single(report.Breaks), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Entries_cut_off_the_end_are_found_by_the_checkpoint_and_its_copy_outside()
    {
        await PrepareAsync();
        var ids = await WriteAsync(5);
        await SealAsync();

        await ExecuteAsync($"DELETE FROM audit_links WHERE sequence > 3; DELETE FROM audit_entries WHERE id IN ('{ids[3]}', '{ids[4]}')");

        var report = await VerifyAsync();
        Assert.Contains("entries were removed from its end", Assert.Single(report.Breaks), StringComparison.Ordinal);

        // The checkpoints go too: the copies kept outside the database still name them.
        await ExecuteAsync("DELETE FROM audit_checkpoints");
        report = await VerifyAsync();
        Assert.Equal(2, report.Breaks.Count(static b => b.Contains("kept outside the database is gone from it or changed", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_forged_checkpoint_is_found()
    {
        await PrepareAsync();
        await WriteAsync(2);

        await ExecuteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"INSERT INTO audit_checkpoints (id, kind, sequence, hash, created_at, key_id, seal) VALUES (gen_random_uuid(), 'Archive', 2, '\\x{Convert.ToHexStringLower(new byte[32])}', now(), '{_key.Id}', '\\x{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))}')"));

        var report = await VerifyAsync();
        Assert.Contains("does not carry the seal of the chain's key", Assert.Single(report.Breaks), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_takes_only_the_number_after_the_last_one()
    {
        // Audit finding DB-08: a link of the largest number left the chain no number to go on with, and nothing audited
        // could be saved any more.
        await PrepareAsync(triggers: true);
        await WriteAsync(2);

        foreach (var number in (long[])[long.MaxValue, (1L << 62) - 1, 5, 4, 2, 1, 0, -1])
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(ForgedLink(number)));
            Assert.Contains(refused.SqlState, (string[])[PostgresErrorCodes.CheckViolation, PostgresErrorCodes.UniqueViolation]);
        }

        await WriteAsync(3);
        var report = await VerifyAsync();
        Assert.True(report.IsWhole, report.Describe());
        Assert.Equal(5, report.HeadSequence);
    }

    [Fact]
    public async Task An_archive_checkpoint_is_written_by_the_owner_alone_and_a_forged_one_moves_no_head()
    {
        await PrepareAsync(triggers: true);
        var writer = $"odc_t_chain_{Guid.NewGuid():N}"[..30];
        await using (var connection = Connection())
        {
            await connection.OpenAsync(Token);
            await RunAsync(connection, $"CREATE ROLE {writer} NOLOGIN; GRANT {writer} TO current_user WITH SET TRUE, INHERIT TRUE; GRANT SELECT, INSERT ON audit_checkpoints, audit_links TO {writer}");
            try
            {
                await RunAsync(connection, $"SET ROLE {writer}");
                foreach (var kind in (string[])["Archive", "Accepted"])
                {
                    var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(connection, ForgedCheckpoint(kind, 1L << 61)));
                    Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
                }

                await RunAsync(connection, ForgedCheckpoint("Periodic", 0));
            }
            finally
            {
                await RunAsync(connection, $"RESET ROLE; DROP OWNED BY {writer}; DROP ROLE {writer}");
            }
        }

        // The owner itself may write one: without the key's seal it moves no head, with or without links.
        await ExecuteAsync(ForgedCheckpoint("Archive", 1L << 61));
        await WriteAsync(1);
        await ExecuteAsync(ForgedCheckpoint("Accepted", 1L << 61));
        await WriteAsync(1);

        var report = await VerifyAsync();
        Assert.Equal(2, report.HeadSequence);
        Assert.Equal(3, report.Breaks.Count(static b => b.Contains("does not carry the seal", StringComparison.Ordinal)));
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(ForgedCheckpoint("Archive", 1L << 62)));
    }

    [Fact]
    public async Task The_operators_acceptance_sets_links_of_impossible_numbers_aside()
    {
        // A link written past the triggers (by a superuser) that leaves one number: the trail takes one more entry, then
        // none, until the operator accepts it.
        await PrepareAsync();
        var first = await WriteAsync(2);
        await ExecuteAsync(ForgedLink((1L << 62) - 2));
        await ExecuteAsync(AuditArchives.AppendOnlySql);
        var stuck = await WriteAsync(1);
        await Assert.ThrowsAnyAsync<Exception>(() => WriteAsync(1));

        await using var services = Services();
        var (before, adopted, quarantined, damaged) = await Trails(services).AcceptAsync(null, Token);

        Assert.False(before.IsWhole);
        Assert.Equal((1L, 2L), (adopted, quarantined));
        Assert.Null(damaged);
        var after = await WriteAsync(1);
        var linked = await LinkedEntriesAsync();
        Assert.Equal([.. first, .. stuck], linked[..3]);
        Assert.Equal(after[0], linked[^1]);
        var report = await VerifyAsync();
        Assert.True(report.IsWhole, report.Describe());
        await using (var context = new MasterDbContext(database.MasterOptions))
        {
            Assert.Equal([(1L << 62) - 2, (1L << 62) - 1], await context.Set<QuarantinedAuditLink>().OrderBy(static l => l.Sequence).Select(static l => l.Sequence).ToListAsync(Token));
        }

        // What was set aside stays, and nothing else of the chain may be deleted that way.
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync("DELETE FROM audit_links_quarantine"));
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync("DELETE FROM audit_links WHERE sequence = 1"));
    }

    [Fact]
    public async Task Entries_cut_off_before_the_checkpoint_the_verification_starts_at_are_found()
    {
        await PrepareAsync();
        await WriteAsync(4);
        await SealAsync();
        await ExecuteAsync("DELETE FROM audit_links WHERE sequence > 2");

        var report = await VerifyAsync(full: false);

        Assert.Contains("entries were removed from its end", Assert.Single(report.Breaks), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(1)]
    public async Task A_copy_a_crash_cut_short_is_written_again_and_breaks_nothing(int lost)
    {
        // Review R5-C01: the fragment got a line end of its own at the next append and was a damaged line for ever.
        await PrepareAsync();
        await WriteAsync(3);
        await using var services = Services();
        var trails = Trails(services);
        Assert.True((await trails.VerifyAsync(null, full: true, byOperator: false, Token)).IsWhole);
        var file = Anchors.FileOf(Trail, _key.Id);
        var sealedBefore = Anchors.Read(Trail, _key.Id).Checkpoints.Select(static c => c.Id).ToList();
        await using (var stream = new FileStream(file, FileMode.Open, FileAccess.Write))
        {
            stream.SetLength(stream.Length - lost);
        }

        await WriteAsync(1);
        for (var round = 0; round < 2; round++)
        {
            var report = await trails.VerifyAsync(null, full: true, byOperator: false, Token);
            Assert.True(report.IsWhole, report.Describe());
        }

        var book = Anchors.Read(Trail, _key.Id);
        Assert.Null(book.Damaged);
        Assert.Equal(sealedBefore.Count + 1, book.Checkpoints.Count);
        Assert.Empty(sealedBefore.Except(book.Checkpoints.Select(static c => c.Id)));
        Assert.EndsWith("}\n", await File.ReadAllTextAsync(file, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_copy_the_file_holds_is_not_written_twice()
    {
        await PrepareAsync();
        await WriteAsync(1);
        await SealAsync();
        var file = Anchors.FileOf(Trail, _key.Id);
        var before = await File.ReadAllTextAsync(file, Token);

        Assert.Equal(0, Anchors.Append(Trail, Anchors.Read(Trail, _key.Id).Checkpoints));

        Assert.Equal(before, await File.ReadAllTextAsync(file, Token));
    }

    [Fact]
    public async Task The_end_cut_off_the_copies_is_told()
    {
        // Review R5-D04: the fragment went without a word, and a line somebody damaged would go the same way.
        await PrepareAsync();
        await WriteAsync(1);
        await SealAsync();
        var checkpoints = Anchors.Read(Trail, _key.Id).Checkpoints;
        await using (var stream = new FileStream(Anchors.FileOf(Trail, _key.Id), FileMode.Open, FileAccess.Write))
        {
            stream.SetLength(stream.Length - 10);
        }

        var logger = new RecordingLogger<AuditAnchors>();
        var anchors = new AuditAnchors(Anchors.Folder, logger);

        Assert.Equal(1, anchors.Append(Trail, checkpoints));
        Assert.Contains("that are no whole line", Assert.Single(logger.Messages), StringComparison.Ordinal);
        Assert.Equal(0, anchors.Append(Trail, checkpoints));
        Assert.Single(logger.Messages);
    }

    [Fact]
    public async Task Damaged_copies_break_the_trail_without_growing_until_the_operator_accepts_it()
    {
        await PrepareAsync();
        await WriteAsync(2);
        await SealAsync();
        await WriteAsync(1);
        await SealAsync();
        var file = Anchors.FileOf(Trail, _key.Id);
        var lines = await File.ReadAllLinesAsync(file, Token);
        lines[1] = lines[1][..40];
        await File.WriteAllTextAsync(file, string.Join('\n', lines) + "\n", Token);
        var damaged = await File.ReadAllTextAsync(file, Token);
        await using var services = Services();
        var trails = Trails(services);

        for (var round = 0; round < 3; round++)
        {
            var broken = await trails.VerifyAsync(null, full: true, byOperator: false, Token);
            Assert.Contains("line 2 of", Assert.Single(broken.Breaks), StringComparison.Ordinal);
            Assert.Equal(damaged, await File.ReadAllTextAsync(file, Token));
        }

        var (before, _, _, aside) = await trails.AcceptAsync(null, Token);

        Assert.False(before.IsWhole);
        Assert.NotNull(aside);
        Assert.Equal(damaged, await File.ReadAllTextAsync(aside, Token));
        Assert.Equal(AuditCheckpointKind.Accepted, Assert.Single(Anchors.Read(Trail, _key.Id).Checkpoints).Kind);
        await using (var context = new MasterDbContext(database.MasterOptions))
        {
            var entry = await context.AuditEntries.SingleAsync(static e => e.Action == AuditActions.AuditChainAccepted, Token);
            Assert.Contains(Path.GetFileName(aside), entry.Details, StringComparison.Ordinal);
        }

        var report = await trails.VerifyAsync(null, full: true, byOperator: false, Token);
        Assert.True(report.IsWhole, report.Describe());
    }

    [Fact]
    public async Task A_checkpoint_removed_from_the_database_is_missed_although_the_copies_end_was_cut_off()
    {
        // Cutting the unfinished end off drops no copy the reading counted: what they show missing stays a break.
        await PrepareAsync();
        await WriteAsync(2);
        await SealAsync();
        await WriteAsync(1);
        await SealAsync();
        await File.AppendAllTextAsync(Anchors.FileOf(Trail, _key.Id), "{\"id\":\"0193", Token);
        await WriteAsync(1);
        await SealAsync();
        Assert.Null(Anchors.Read(Trail, _key.Id).Damaged);
        await ExecuteAsync("DELETE FROM audit_checkpoints WHERE sequence > 2; DELETE FROM audit_links WHERE sequence > 2; DELETE FROM audit_entries WHERE id NOT IN (SELECT entry_id FROM audit_links)");
        await using var services = Services();
        var trails = Trails(services);

        for (var round = 0; round < 2; round++)
        {
            var report = await trails.VerifyAsync(null, full: true, byOperator: false, Token);
            Assert.Contains(report.Breaks, static b => b.Contains("gone from it or changed", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task The_archive_keeps_its_boundary_and_the_verification_starts_there()
    {
        var connectionString = await PrepareAsync(triggers: true);
        var old = await WriteAsync(3, at: Cut.AddDays(-10));
        var kept = await WriteAsync(2, at: Cut.AddDays(10));
        var archives = new AuditArchives(null!, null!, null!, null!, null!, null!, _time, Trails());
        var fileKey = EncryptedFile.NewKey();

        var archive = await archives.ArchiveAsync(connectionString, fileKey, "platform", Path.Combine(_folder.Path, "archives"), Cut, Token);

        Assert.Equal(3, archive.Count);
        var lines = new List<string>();
        await foreach (var line in AuditArchives.ReadAsync(archive.File!, fileKey, Token))
        {
            lines.Add(line);
        }

        Assert.All(lines, static line => Assert.Contains("\"chain_sequence\":", line, StringComparison.Ordinal));
        Assert.Contains("\"chain_sequence\":3", lines[^1], StringComparison.Ordinal);
        var linked = await LinkedEntriesAsync();
        Assert.Equal(3, linked.Count);
        Assert.Equal(kept, linked[..2]);
        Assert.Empty(linked.Intersect(old));

        var report = await VerifyAsync();
        Assert.True(report.IsWhole, report.Describe());
        Assert.Equal(3, report.Start);
        Assert.Equal(6, report.HeadSequence);
        Assert.Contains(Anchors.Read(Trail, _key.Id).Checkpoints, static c => c is { Kind: AuditCheckpointKind.Archive, Sequence: 3 });

        // Outside an archiving the links and checkpoints stay as they are.
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync("DELETE FROM audit_links WHERE sequence = 4"));
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync("UPDATE audit_links SET hash = hash WHERE sequence = 4"));
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync("DELETE FROM audit_checkpoints"));
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync("TRUNCATE audit_links"));
    }

    [Fact]
    public async Task An_archive_names_the_entry_whose_date_keeps_older_ones()
    {
        // Review R5-C07: one entry of a wrong clock keeps every later one, and the operator was told that none was that old.
        var connectionString = await PrepareAsync(triggers: true);
        await WriteAsync(2, at: Cut.AddDays(-20));
        var later = Assert.Single(await WriteAsync(1, at: Cut.AddDays(30)));
        await WriteAsync(3, at: Cut.AddDays(-10));
        var archives = new AuditArchives(null!, null!, null!, null!, null!, null!, _time, Trails());
        var expected = new AuditArchiveHold(later, Cut.AddDays(30), 3, 3);

        var first = await archives.ArchiveAsync(connectionString, EncryptedFile.NewKey(), "platform", Path.Combine(_folder.Path, "archives"), Cut, Token);
        Assert.Equal((2L, expected), (first.Count, first.HeldBy));

        // Now it is the first one of the chain, and nothing at all is archived.
        var second = await archives.ArchiveAsync(connectionString, EncryptedFile.NewKey(), "platform", Path.Combine(_folder.Path, "archives"), Cut, Token);
        Assert.Equal((0L, (string?)null, expected), (second.Count, second.File, second.HeldBy));

        // An archive by a day after that date holds nothing back.
        var third = await archives.ArchiveAsync(connectionString, EncryptedFile.NewKey(), "platform", Path.Combine(_folder.Path, "archives"), Cut.AddDays(31), Token);
        Assert.Null(third.HeldBy);
        Assert.Equal(4, third.Count);
    }

    [Fact]
    public async Task Writers_of_one_trail_at_once_take_their_numbers_one_after_another()
    {
        await PrepareAsync();
        const int Writers = 8;
        const int Saves = 15;

        // The connections of the pool and the chain's statements are prepared first, so neither measurement pays for them.
        await Task.WhenAll(Enumerable.Range(0, Writers).Select(_ => Task.Run(() => WriteAsync(1))));
        await PrepareAsync();
        var plain = await TimeAsync(() => Task.WhenAll(Enumerable.Range(0, Writers).Select(_ => Task.Run(async () =>
        {
            for (var save = 0; save < Saves; save++)
            {
                await using var context = new MasterDbContext(database.MasterOptions);
                context.AuditEntries.Add(Entry(Now));
                await context.SaveChangesAsync(Token);
            }
        }))));
        await PrepareAsync();
        var chained = await TimeAsync(() => Task.WhenAll(Enumerable.Range(0, Writers).Select(_ => Task.Run(async () =>
        {
            for (var save = 0; save < Saves; save++)
            {
                await WriteAsync(1);
            }
        }))));

        var linked = await LinkedEntriesAsync();
        Assert.Equal(Writers * Saves, linked.Count);
        Assert.Equal(linked.Count, linked.Distinct().Count());
        var report = await VerifyAsync();
        Assert.True(report.IsWhole, report.Describe());
        Assert.Equal(Writers * Saves, report.HeadSequence);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Writers} writers × {Saves} saves of one entry: {plain.TotalMilliseconds:F0} ms without the chain, {chained.TotalMilliseconds:F0} ms with it"));
    }

    [Fact]
    public async Task The_readiness_counts_the_trails_whose_newest_outcome_is_a_break()
    {
        await PrepareAsync();
        await WriteOutcomesAsync(
            Outcome(AuditActions.AuditChainBroken, "platform", Now.AddHours(-2)),
            Outcome(AuditActions.AuditChainVerified, "platform", Now.AddHours(-1)),
            Outcome(AuditActions.AuditChainVerified, "a", Now.AddHours(-2)),
            Outcome(AuditActions.AuditChainBroken, "a", Now.AddHours(-1)),
            Outcome(AuditActions.AuditChainBroken, "b", Now.AddHours(-2)),
            Outcome(AuditActions.AuditChainAccepted, "b", Now.AddHours(-1)),
            Outcome(AuditActions.AuditChainKeyCreated, "c", Now));

        Assert.Equal(1, await CountBrokenAsync(Trails()));
    }

    [Fact]
    public async Task A_row_somebody_inserted_does_not_make_a_broken_trail_look_whole()
    {
        // Audit finding DB-09: the newest outcome was the one with the latest date, and the application role may insert
        // any row with any date.
        await PrepareAsync();
        await WriteOutcomesAsync(Outcome(AuditActions.AuditChainBroken, "a", Now));
        var forged = Outcome(AuditActions.AuditChainVerified, "a", new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero));
        await using (var plain = new MasterDbContext(database.MasterOptions))
        {
            plain.AuditEntries.Add(forged);
            await plain.SaveChangesAsync(Token);
        }

        Assert.Equal(1, await CountBrokenAsync(Trails()));

        // Nor with a link of its own: it does not carry the chain's key.
        await ExecuteAsync(ForgedLink(2, forged.Id));
        Assert.Equal(1, await CountBrokenAsync(Trails()));

        // A real outcome written later does, whatever its date.
        await WriteOutcomesAsync(Outcome(AuditActions.AuditChainVerified, "a", Now.AddDays(-1)));
        Assert.Equal(0, await CountBrokenAsync(Trails()));
    }

    [Fact]
    public async Task A_server_remembers_the_break_it_found_until_a_later_outcome()
    {
        await PrepareAsync();
        var ids = await WriteAsync(2);
        await ExecuteAsync($"UPDATE audit_entries SET details = 'Підмінено' WHERE id = '{ids[1]}'");
        await using var services = Services();
        var trails = Trails(services);

        Assert.False((await trails.VerifyAsync(null, full: true, byOperator: false, Token)).IsWhole);
        Assert.Equal(1, await CountBrokenAsync(trails));

        // The entry about the break is gone from the trail: this server still knows.
        await ExecuteAsync($"DELETE FROM audit_links WHERE sequence > 2; DELETE FROM audit_entries WHERE action = '{AuditActions.AuditChainBroken}'");
        Assert.Equal(1, await CountBrokenAsync(trails));
        Assert.Equal(0, await CountBrokenAsync(Trails()));

        // The operator's acceptance, by another process, ends it here too.
        await Trails(services).AcceptAsync(null, Token);
        Assert.Equal(0, await CountBrokenAsync(trails));
    }

    [Fact]
    public async Task A_database_older_than_the_copies_of_its_checkpoints_is_trusted_only_once_it_was_accepted_and_verified_whole()
    {
        // Review round 14 (R5-E02): the files written after the moment a database was put back to have no row in it, and the
        // sweep of the stored files deleted them. It asks this before it judges a file by its row.
        await PrepareAsync();
        await WriteAsync(3);
        await using var services = Services();
        var before = Trails(services);
        Assert.False(before.IsFoundWhole(null));
        Assert.True((await before.VerifyAsync(null, full: false, byOperator: false, Token)).IsWhole);
        Assert.False(before.IsFoundWhole(null));
        Assert.True((await before.VerifyAsync(null, full: true, byOperator: false, Token)).IsWhole);
        Assert.True(before.IsFoundWhole(null));

        // Back to the first entry; the copies of the later checkpoints stay outside.
        await ExecuteAsync("DELETE FROM audit_checkpoints WHERE sequence > 1; DELETE FROM audit_links WHERE sequence > 1; DELETE FROM audit_entries WHERE id NOT IN (SELECT entry_id FROM audit_links)");
        Assert.False((await before.VerifyAsync(null, full: false, byOperator: false, Token)).IsWhole);
        Assert.False(before.IsFoundWhole(null));

        var after = Trails(services);
        Assert.False((await after.VerifyAsync(null, full: true, byOperator: false, Token)).IsWhole);
        Assert.False(after.IsFoundWhole(null));

        await after.AcceptAsync(null, Token);
        Assert.False(after.IsFoundWhole(null));
        Assert.True((await after.VerifyAsync(null, full: true, byOperator: false, Token)).IsWhole);
        Assert.True(after.IsFoundWhole(null));
    }

    [Fact]
    public async Task A_whole_verification_that_did_not_end_is_tried_again_after_an_hour_and_told_when_overdue()
    {
        // Review R5-C07: a whole verification that was cut off put the next one off by a whole interval, without a word.
        var interval = TimeSpan.FromHours(6);
        await PrepareAsync();
        var ids = await WriteAsync(3);
        await using var services = Services();
        using var registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), _time);
        var trails = Trails(services, registry);
        await trails.VerifyDueAsync(interval, Token);

        // The change of a sealed entry is seen by a whole verification alone.
        await ExecuteAsync($"UPDATE audit_entries SET details = 'Підмінено' WHERE id = '{ids[0]}'");
        _time.Advance(TimeSpan.FromMinutes(30));
        await trails.VerifyDueAsync(interval, Token);
        Assert.Equal(0, await CountBrokenAsync(trails));

        _time.Advance(interval);
        await WithoutLinksAsync(() => trails.VerifyDueAsync(interval, Token));
        _time.Advance(TimeSpan.FromMinutes(15));
        await trails.VerifyDueAsync(interval, Token);
        Assert.Equal(0, await CountBrokenAsync(trails));

        _time.Advance(AuditTrails.WholeRetryPause);
        await trails.VerifyDueAsync(interval, Token);
        Assert.Equal(1, await CountBrokenAsync(trails));
        Assert.Equal(0, trails.CountOverdue());

        // None came to its end for two intervals.
        _time.Advance(interval + interval + TimeSpan.FromMinutes(1));
        await WithoutLinksAsync(() => trails.VerifyDueAsync(interval, Token));
        Assert.Equal(1, trails.CountOverdue());

        _time.Advance(AuditTrails.WholeRetryPause);
        await trails.VerifyDueAsync(interval, Token);
        Assert.Equal(0, trails.CountOverdue());
    }

    /// <summary>
    /// An entry of the trail.
    /// </summary>
    /// <param name="occurredAt">When it happened.</param>
    /// <returns>The entry.</returns>
    private static AuditEntry Entry(DateTimeOffset occurredAt) =>
        new(occurredAt, "users.updated", Guid.NewGuid(), "admin@odc.local", "User", Guid.NewGuid().ToString(), "Змінено", "127.0.0.1");

    /// <summary>
    /// An entry about a trail's chain.
    /// </summary>
    /// <param name="action">The outcome.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="occurredAt">When.</param>
    /// <returns>The entry.</returns>
    private static AuditEntry Outcome(string action, string trail, DateTimeOffset occurredAt) =>
        new(occurredAt, action, null, "audit-verify", AuditTrails.EntityType, trail, "Перевірка", null);

    /// <summary>
    /// Measures a piece of work.
    /// </summary>
    /// <param name="work">The work.</param>
    /// <returns>How long it took.</returns>
    private static async Task<TimeSpan> TimeAsync(Func<Task> work)
    {
        var started = Stopwatch.GetTimestamp();
        await work();
        return Stopwatch.GetElapsedTime(started);
    }

    /// <summary>
    /// The statement that inserts a link without the chain's key.
    /// </summary>
    /// <param name="sequence">Its number.</param>
    /// <param name="entry">Its entry (else none that exists).</param>
    /// <returns>The statement.</returns>
    private static string ForgedLink(long sequence, Guid? entry = null)
        => string.Create(CultureInfo.InvariantCulture, $"INSERT INTO audit_links (sequence, entry_id, hash) VALUES ({sequence}, '{entry ?? Guid.NewGuid()}', '\\x{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))}')");

    /// <summary>
    /// Runs statements on an open connection.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The statements.</param>
    /// <returns>A task.</returns>
    private static async Task RunAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }

    /// <summary>
    /// Empties the databases, with or without the trail's triggers (without them the test changes the rows as the
    /// database's owner or a superuser would, past the trigger), forgets the copies kept outside it and begins the trail's
    /// chain.
    /// </summary>
    /// <param name="triggers">Whether to put the triggers in place.</param>
    /// <param name="begin">Whether to begin the chain (nothing is linked before).</param>
    /// <returns>The master's connection.</returns>
    private async Task<string> PrepareAsync(bool triggers = false, bool begin = true)
    {
        database.Reset();
        if (Directory.Exists(Anchors.Folder))
        {
            Directory.Delete(Anchors.Folder, recursive: true);
        }

        string connectionString;
        await using (var master = new MasterDbContext(database.MasterOptions))
        {
            if (triggers)
            {
                await master.Database.ExecuteSqlRawAsync(AuditArchives.AppendOnlySql, Token);
            }

            connectionString = master.Database.GetConnectionString()!;
        }

        if (begin)
        {
            await BeginAsync();
        }

        return connectionString;
    }

    /// <summary>
    /// The keys of the chains, holding the test's key.
    /// </summary>
    /// <param name="key">Another key than the test's, if any.</param>
    /// <returns>The keys.</returns>
    private AuditChainKeys Keys(AuditChainKey? key = null)
    {
        var keys = new AuditChainKeys(null!, null!, Anchors, _time, NullLogger<AuditChainKeys>.Instance);
        keys.Use(key ?? _key);
        return keys;
    }

    /// <summary>
    /// The trails, as far as the archive and the beginning of a chain need them.
    /// </summary>
    /// <returns>The trails.</returns>
    private AuditTrails Trails() => new(null!, null!, null!, null!, null!, Keys(), Anchors, _time, NullLogger<AuditTrails>.Instance);

    /// <summary>
    /// The trails, as far as a verification and an acceptance of the platform's trail need them.
    /// </summary>
    /// <param name="services">The services (<see cref="Services"/>).</param>
    /// <param name="registry">The registry, for a round over every trail.</param>
    /// <returns>The trails.</returns>
    private AuditTrails Trails(ServiceProvider services, OrganizationRegistry? registry = null)
    {
        using var context = new MasterDbContext(database.MasterOptions);
        var master = new MasterDatabase(context.Database.GetConnectionString()!, new DatabaseOptions { SeparateRole = false });
        return new AuditTrails(services.GetRequiredService<IServiceScopeFactory>(), master, registry!, null!, new OrganizationSchema(), Keys(), Anchors, _time, NullLogger<AuditTrails>.Instance);
    }

    /// <summary>
    /// The services of a master context that chains the entries it saves.
    /// </summary>
    /// <returns>The services.</returns>
    private ServiceProvider Services() => new ServiceCollection()
        .AddScoped(_ => new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions)
            .AddInterceptors(new AuditChainInterceptor(Keys(), new OrganizationContext()))
            .Options))
        .BuildServiceProvider();

    /// <summary>
    /// Counts the broken trails as the readiness check does.
    /// </summary>
    /// <param name="trails">The trails.</param>
    /// <returns>The number.</returns>
    private async Task<int> CountBrokenAsync(AuditTrails trails)
    {
        await using var context = new MasterDbContext(database.MasterOptions);
        return await trails.CountBrokenAsync(context, Token);
    }

    /// <summary>
    /// Writes outcomes one after another, each chained by its save.
    /// </summary>
    /// <param name="outcomes">The outcomes.</param>
    /// <returns>A task.</returns>
    private async Task WriteOutcomesAsync(params AuditEntry[] outcomes)
    {
        await using var services = Services();
        foreach (var outcome in outcomes)
        {
            await using var scope = services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            context.AuditEntries.Add(outcome);
            await context.SaveChangesAsync(Token);
        }
    }

    /// <summary>
    /// The statement that inserts a checkpoint without the chain's seal.
    /// </summary>
    /// <param name="kind">Its kind.</param>
    /// <param name="sequence">The link it claims to seal.</param>
    /// <returns>The statement.</returns>
    private string ForgedCheckpoint(string kind, long sequence)
        => string.Create(CultureInfo.InvariantCulture, $"INSERT INTO audit_checkpoints (id, kind, sequence, hash, created_at, key_id, seal) VALUES (gen_random_uuid(), '{kind}', {sequence}, '\\x{Convert.ToHexStringLower(new byte[32])}', now(), '{_key.Id}', '\\x{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))}')");

    /// <summary>
    /// Writes entries in one save of a context that chains them.
    /// </summary>
    /// <param name="count">How many.</param>
    /// <param name="key">Another key than the test's, if any.</param>
    /// <param name="at">When they happened (else now).</param>
    /// <returns>Their identifiers, in the order written.</returns>
    private async Task<List<Guid>> WriteAsync(int count, AuditChainKey? key = null, DateTimeOffset? at = null)
    {
        using var keys = Keys(key);
        var options = new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions)
            .AddInterceptors(new AuditChainInterceptor(keys, new OrganizationContext()))
            .Options;
        await using var context = new MasterDbContext(options);
        var entries = Enumerable.Range(0, count).Select(i => Entry((at ?? Now).AddSeconds(i))).ToList();
        context.AuditEntries.AddRange(entries);
        await context.SaveChangesAsync(Token);
        return [.. entries.Select(static e => e.Id)];
    }

    /// <summary>
    /// Begins the trail's chain (the beginning and the head sealed, their copies kept outside the database).
    /// </summary>
    /// <returns>A task.</returns>
    private async Task BeginAsync()
    {
        await using var master = new MasterDbContext(database.MasterOptions);
        await Trails().PrepareArchiveAsync(master.Database.GetConnectionString()!, Trail, Token);
    }

    /// <summary>
    /// Seals the chain's head with a checkpoint and copies it outside the database (what a verification of a whole chain
    /// does).
    /// </summary>
    /// <returns>A task.</returns>
    private async Task SealAsync()
    {
        await using var connection = Connection();
        await connection.OpenAsync(Token);
        var (sequence, hash) = await AuditChain.HeadAsync(connection, null, _key, Trail, Token);
        var checkpoint = await AuditChain.WriteCheckpointAsync(connection, null, _key, Trail, AuditCheckpointKind.Periodic, sequence, hash, Now, Token);
        Anchors.Append(Trail, [checkpoint]);
    }

    /// <summary>
    /// Verifies the trail.
    /// </summary>
    /// <param name="full">Whether to verify whole.</param>
    /// <returns>The report.</returns>
    private async Task<AuditChainReport> VerifyAsync(bool full = true)
    {
        await using var connection = Connection();
        await connection.OpenAsync(Token);
        return await AuditChain.VerifyAsync(connection, _key, Trail, Anchors.Read(Trail, _key.Id), full, Token);
    }

    /// <summary>
    /// The entries of the links, in the chain's order.
    /// </summary>
    /// <returns>The entries.</returns>
    private async Task<List<Guid>> LinkedEntriesAsync()
    {
        await using var connection = Connection();
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand("SELECT entry_id FROM audit_links ORDER BY sequence", connection);
        await using var reader = await command.ExecuteReaderAsync(Token);
        List<Guid> entries = [];
        while (await reader.ReadAsync(Token))
        {
            entries.Add(reader.GetGuid(0));
        }

        return entries;
    }

    /// <summary>
    /// Runs statements on the master as its owner.
    /// </summary>
    /// <param name="sql">The statements.</param>
    /// <returns>A task.</returns>
    private async Task ExecuteAsync(string sql)
    {
        await using var connection = Connection();
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }

    /// <summary>
    /// Does something while the chain cannot be read (its table has another name).
    /// </summary>
    /// <param name="work">The work.</param>
    /// <returns>A task.</returns>
    private async Task WithoutLinksAsync(Func<Task> work)
    {
        await ExecuteAsync("ALTER TABLE audit_links RENAME TO audit_links_away");
        try
        {
            await work();
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE audit_links_away RENAME TO audit_links");
        }
    }

    /// <summary>
    /// A connection to the master.
    /// </summary>
    /// <returns>The connection (not open).</returns>
    private NpgsqlConnection Connection()
    {
        using var master = new MasterDbContext(database.MasterOptions);
        return new NpgsqlConnection(master.Database.GetConnectionString());
    }
}
