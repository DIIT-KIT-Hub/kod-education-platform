using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// The record of the erased accounts outside the master database (review R5-C03): a backup of the platform made before an
/// erasure brings the person's data back, and nothing in it knows of the erasure, so the restore reads it here and erases
/// again. One JSON line per account in <c>Organizations:BackupRoot/audit/erasures.jsonl</c>: its identifier, the moment and a
/// seal, nothing of the person.
/// </summary>
/// <remarks>
/// The seal is an HMAC with a key derived from the one of the audit chains, which the master's backup carries: whoever may
/// only write into the folder cannot have an account erased by a restore. The erasure writes its line right after its save;
/// every start and every backup of the platform add what is missing (<see cref="CompleteAsync"/>).
/// </remarks>
/// <param name="file">The file.</param>
/// <param name="keys">The key of the audit chains.</param>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class ErasureLedger(string file, AuditChainKeys keys, IServiceScopeFactory scopes, TimeProvider timeProvider)
{
    /// <summary>
    /// The name of the file in the folder of the audit archives.
    /// </summary>
    public const string FileName = "erasures.jsonl";

    /// <summary>
    /// Gets the file.
    /// </summary>
    public string File { get; } = file;

    /// <summary>
    /// Records erased accounts, each once.
    /// </summary>
    /// <param name="accounts">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many the record did not hold yet.</returns>
    public async Task<int> RecordAsync(IReadOnlyCollection<Guid> accounts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        if (accounts.Count == 0)
        {
            return 0;
        }

        var key = (await keys.GetAsync(cancellationToken)).Erasures;
        var now = timeProvider.GetUtcNow();
        return DurableLines.Append(
            File,
            static line => Parse(line) is not null,
            lines =>
            {
                var held = lines.Select(Parse).OfType<Line>().Where(line => IsSealed(line, key)).Select(static line => line.Account).ToHashSet();
                return [.. accounts.Where(held.Add).Select(account => JsonSerializer.Serialize(new Line(account, now, SealOf(account, now, key)), JsonSerializerOptions.Web))];
            });
    }

    /// <summary>
    /// Records every erased account of the master database the record does not hold (one erased by an earlier version, or by
    /// a command that ended before its line).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were added.</returns>
    public async Task<int> CompleteAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var erased = await ErasedAccounts.ReadAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), cancellationToken);
        return await RecordAsync([.. erased.Select(static profile => profile.Id)], cancellationToken);
    }

    /// <summary>
    /// Reads the record.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What it holds.</returns>
    public async Task<ErasureRecord> ReadAsync(CancellationToken cancellationToken)
    {
        if (!System.IO.File.Exists(File))
        {
            return new ErasureRecord(false, new HashSet<Guid>(), 0);
        }

        var key = (await keys.GetAsync(cancellationToken)).Erasures;
        var lines = DurableLines.Read(File);
        HashSet<Guid> accounts = [];
        List<Line?> refused = [];
        for (var i = 0; i < lines.Length; i++)
        {
            var line = Parse(lines[i]);
            if (line is not null && IsSealed(line, key))
            {
                accounts.Add(line.Account);
            }
            else if (line is not null || (lines[i].Length > 0 && i < lines.Length - 1))
            {
                // The last line of a write a crash cut short is none; any other is damage.
                refused.Add(line);
            }
        }

        return new ErasureRecord(true, accounts, refused.Count(line => line is null || !accounts.Contains(line.Account)));
    }

    /// <summary>
    /// The seal of a line.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="recorded">When it was recorded.</param>
    /// <param name="key">The key.</param>
    /// <returns>The seal (hexadecimal).</returns>
    private static string SealOf(Guid account, DateTimeOffset recorded, byte[] key)
        => Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"ODC-ERASURE-1\n{account:N}\n{recorded.UtcTicks}"))));

    /// <summary>
    /// Whether a line carries its seal.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="key">The key.</param>
    /// <returns>The result.</returns>
    private static bool IsSealed(Line line, byte[] key)
        => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(line.Seal), Encoding.UTF8.GetBytes(SealOf(line.Account, line.RecordedAt, key)));

    /// <summary>
    /// Reads a line.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The line, or <see langword="null"/> when the text is none.</returns>
    private static Line? Parse(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<Line>(text, JsonSerializerOptions.Web) is { Seal: not null } line && line.Account != Guid.Empty ? line : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// One erased account.
    /// </summary>
    /// <param name="Account">The account.</param>
    /// <param name="RecordedAt">When it was recorded.</param>
    /// <param name="Seal">The seal of both.</param>
    private sealed record Line(Guid Account, DateTimeOffset RecordedAt, string Seal);
}
