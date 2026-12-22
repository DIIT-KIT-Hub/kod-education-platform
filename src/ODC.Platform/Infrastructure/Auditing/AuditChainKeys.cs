using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The key of the audit chains (<see cref="AuditChainKey"/>): a secret of the platform (<see cref="PlatformSecret"/>
/// <see cref="SecretName"/>) encrypted with Data Protection, whose keys the databases never hold in the clear, kept
/// decrypted in memory once read. The start asks for it before anything writes an entry; it is created the first time,
/// in a save of its own that audits it (the chain of that very entry takes the new key). A master that lost the key
/// while chains made with it remain gets a new one — the chains then fail their verification until the operator accepts
/// each trail (<c>audit-verify accept</c>) —, and that is logged as critical and audited.
/// </summary>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="secrets">Encrypts the key.</param>
/// <param name="anchors">The checkpoints kept outside the databases (a trace of an earlier key).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed partial class AuditChainKeys(
    IServiceScopeFactory scopes,
    OrganizationSecrets secrets,
    AuditAnchors anchors,
    TimeProvider timeProvider,
    ILogger<AuditChainKeys> logger) : IDisposable
{
    /// <summary>
    /// The name of the secret.
    /// </summary>
    public const string SecretName = "audit-chain";

    /// <summary>
    /// The purpose's owner of the secret's encryption (none of an organization's or the platform's files).
    /// </summary>
    private const string Owner = "audit-chain";

    /// <summary>
    /// Serializes the reading and the creation.
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// The key being created, for the chain of the save that creates it.
    /// </summary>
    private readonly AsyncLocal<AuditChainKey?> _creating = new();

    /// <summary>
    /// The key.
    /// </summary>
    private AuditChainKey? _key;

    /// <summary>
    /// Gets the key, creating it the first time.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    public async Task<AuditChainKey> GetAsync(CancellationToken cancellationToken)
    {
        if ((_key ?? _creating.Value) is { } known)
        {
            return known;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _key ??= await ReadOrCreateAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// Uses a key given from outside instead of the master's secret (the tests' chains).
    /// </summary>
    /// <param name="key">The key.</param>
    internal void Use(AuditChainKey key) => _key = key;

    /// <summary>
    /// Logs a key created while chains of an earlier one remain.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="key">The new key's fingerprint.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The key of the audit chains was missing although chains made with an earlier key remain: a new key ({Key}) was created, and every trail fails its verification until the operator accepts it (audit-verify accept)")]
    private static partial void LogKeyReplaced(ILogger logger, string key);

    /// <summary>
    /// Reads the key, or creates it (audited in the same save).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    private async Task<AuditChainKey> ReadOrCreateAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var stored = await master.PlatformSecrets.AsNoTracking().FirstOrDefaultAsync(static s => s.Name == SecretName, cancellationToken);
        if (stored is not null)
        {
            return new AuditChainKey(secrets.UnprotectFileKey(Owner, stored.Value));
        }

        var secret = RandomNumberGenerator.GetBytes(32);
        var candidate = new AuditChainKey(secret);
        var earlier = await master.Set<AuditCheckpoint>().AnyAsync(cancellationToken)
            || await master.Set<AuditLink>().AnyAsync(cancellationToken)
            || (Directory.Exists(anchors.Folder) && Directory.EnumerateFiles(anchors.Folder, "*.jsonl").Any());
        master.PlatformSecrets.Add(new PlatformSecret(SecretName, secrets.ProtectFileKey(Owner, secret), timeProvider.GetUtcNow()));
        scope.ServiceProvider.GetRequiredService<IAuditLogger>().Add(
            AuditActions.AuditChainKeyCreated,
            nameof(PlatformSecret),
            SecretName,
            earlier
                ? $"Створено новий ключ ланцюжків журналів аудиту ({candidate.Id}), хоча ланцюжки з попереднім ключем лишилися: він утрачений. Кожен журнал не пройде перевірку, доки оператор не прийме його (audit-verify accept)"
                : $"Створено ключ ланцюжків журналів аудиту ({candidate.Id})",
            AuditTrail.Platform);

        // The entry of this very save is chained with the new key.
        _creating.Value = candidate;
        try
        {
            await master.SaveChangesAsync(cancellationToken);
            if (earlier)
            {
                LogKeyReplaced(logger, candidate.Id);
            }

            return candidate;
        }
        catch (DbUpdateException)
        {
            // Another server created it first: use theirs.
            master.ChangeTracker.Clear();
            stored = await master.PlatformSecrets.AsNoTracking().FirstAsync(static s => s.Name == SecretName, cancellationToken);
            return new AuditChainKey(secrets.UnprotectFileKey(Owner, stored.Value));
        }
        finally
        {
            _creating.Value = null;
        }
    }
}
