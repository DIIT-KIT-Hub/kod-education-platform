using System.Buffers.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// Keeps the one <see cref="VapidKey"/> of the cabinet among the platform's secrets, encrypted with Data Protection. It is
/// created the first time somebody needs it, in a save of its own that audits it, and never replaced: every subscription is
/// bound to it.
/// </summary>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="dataProtection">Data Protection.</param>
/// <param name="time">The clock.</param>
internal sealed class VapidKeys(IServiceScopeFactory scopes, IDataProtectionProvider dataProtection, TimeProvider time) : IDisposable
{
    /// <summary>
    /// The name of the secret.
    /// </summary>
    internal const string SecretName = "web-push";

    /// <summary>
    /// The purpose of the encryption.
    /// </summary>
    internal const string Purpose = "ODC.Notifications.WebPush.v1";

    /// <summary>
    /// Serializes the reading and the creation.
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// The key, once read.
    /// </summary>
    private VapidKey? _key;

    /// <summary>
    /// Gets the key, creating it the first time.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    public async Task<VapidKey> GetAsync(CancellationToken cancellationToken)
    {
        if (_key is { } known)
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
    /// Finds the stored key.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="protector">Decrypts it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key, or <see langword="null"/> when there is none yet.</returns>
    private static async Task<VapidKey?> FindAsync(MasterDbContext master, IDataProtector protector, CancellationToken cancellationToken)
    {
        var stored = await master.PlatformSecrets.AsNoTracking().FirstOrDefaultAsync(static s => s.Name == SecretName, cancellationToken);
        return stored is null ? null : new VapidKey(protector.Unprotect(Base64Url.DecodeFromChars(stored.Value)));
    }

    /// <summary>
    /// Reads the key, or creates it (audited in the same save).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    private async Task<VapidKey> ReadOrCreateAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var protector = dataProtection.CreateProtector(Purpose);
        if (await FindAsync(master, protector, cancellationToken) is { } existing)
        {
            return existing;
        }

        var secret = VapidKey.Create();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLogger>();
        master.PlatformSecrets.Add(new PlatformSecret(SecretName, Base64Url.EncodeToString(protector.Protect(secret)), time.GetUtcNow()));
        audit.Add(AuditActions.PushKeyCreated, nameof(PlatformSecret), SecretName, "Створено ключ сповіщень у браузері", AuditTrail.Platform);
        try
        {
            await master.SaveChangesAsync(cancellationToken);
            return new VapidKey(secret);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            // Another server created it first: theirs is the key.
            audit.Discard();
            master.DiscardChanges();
            return await FindAsync(master, protector, cancellationToken) ?? throw new InvalidOperationException("The key of the push notifications is gone right after it was created.", exception);
        }
    }
}
