using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The keys of the files: one per organization (in its registry row) and one of the platform (requests to the support,
/// images, the trails of deleted organizations; <see cref="PlatformSecret"/>), each encrypted with Data Protection and kept
/// decrypted in memory once used. While a key is being changed (<see cref="FileKeyRotation"/>, audit finding DB-12) its owner
/// has two, the current one and the previous one (<see cref="FileKeyRing"/>). A server learns of a change as it reads the
/// registry again, the platform's keys at the latest after <see cref="PlatformLifetime"/>; a file that names a key it does
/// not know makes it read them at once. The platform's key is created the first time it is needed — the start asks for it —
/// and only when nothing shows it existed before (review R5-V07): a master database restored from a copy older than the
/// key, or another master database configured, would otherwise get a new key in silence, and every file and archive of
/// the platform would become unreadable. The creation is audited in the platform's trail.
/// </summary>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="secrets">Decrypts the keys.</param>
/// <param name="storage">The storage settings (the platform's folder).</param>
/// <param name="organizations">The settings of organizations (the folder of the audit archives).</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="stores">Where the files are (null: the private folder).</param>
public sealed class FileKeys(
    IServiceScopeFactory scopes,
    OrganizationSecrets secrets,
    IOptions<StorageOptions> storage,
    IOptions<OrganizationOptions> organizations,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    BlobStores? stores = null) : IDisposable
{
    /// <summary>
    /// How long the platform's keys are used before they are read again (as long as the registry of organizations is).
    /// </summary>
    internal static readonly TimeSpan PlatformLifetime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The decrypted keys of organizations by their encrypted form (a new key is a new entry).
    /// </summary>
    private readonly ConcurrentDictionary<string, byte[]> _organizations = new(StringComparer.Ordinal);

    /// <summary>
    /// Serializes the reading and the creation of the platform's key.
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// The decrypted keys of the platform as last read.
    /// </summary>
    private volatile PlatformKeys? _platform;

    /// <summary>
    /// Gets the key of an organization's files (the one new files are written with).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The key.</returns>
    /// <exception cref="OrganizationKeyMissingException">When the registry holds no key of the organization: every
    /// organization gets one as it is registered, so a missing one was lost, and none is made in its place.</exception>
    public byte[] Of(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return Unprotect(organization.Id, organization.FileKey ?? throw new OrganizationKeyMissingException(organization.Code, organization.Id));
    }

    /// <summary>
    /// Gets the key of the platform's files (the one new files are written with), creating it the first time — unless
    /// something shows it existed (review R5-V07).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    /// <exception cref="PlatformKeyMissingException">When the master database holds no key but files, archives or rows
    /// of the platform encrypted with one exist.</exception>
    public async Task<byte[]> GetPlatformKeyAsync(CancellationToken cancellationToken)
        => (await GetPlatformRingAsync(cancellationToken)).Current;

    /// <summary>
    /// Creates the encrypted key of a new organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The encrypted key.</returns>
    public string NewFor(Guid organizationId) => secrets.ProtectFileKey(OrganizationSecrets.OwnerOf(organizationId), EncryptedFile.NewKey());

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// The archives of the audit trail written with the platform's key: the platform's own (<c>platform-before-…</c>), the
    /// trails deleted organizations left (<c>…-deleted-…</c>) and restores replaced (<c>…-replaced-…</c>), what was rescued
    /// of a damaged archive of one (<c>….partial.jsonl.odc</c>) and the operator's archives of an organization the registry
    /// no longer holds (given to the platform when it was deleted).
    /// </summary>
    /// <param name="master">The master database (the registry).</param>
    /// <param name="folder">The folder of the archives.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their paths, in name order (none when the folder does not exist).</returns>
    internal static async Task<List<string>> PlatformArchivesAsync(MasterDbContext master, string folder, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var known = (await master.Organizations.AsNoTracking().Select(static o => o.Id).ToListAsync(cancellationToken))
            .Select(static id => id.ToString("N", System.Globalization.CultureInfo.InvariantCulture))
            .ToHashSet(StringComparer.Ordinal);
        var archives = Directory.EnumerateFiles(folder, "*.jsonl.odc")
            .Where(file => Path.GetFileName(file) is var name
                && (name.StartsWith(AuditArchives.PlatformTrail + "-before-", StringComparison.Ordinal)
                    || name.Contains("-deleted-", StringComparison.Ordinal)
                    || name.Contains(AuditArchives.ReplacedMark, StringComparison.Ordinal)
                    || name.EndsWith(AuditArchives.PartialExtension, StringComparison.Ordinal)
                    || (name.Contains("-before-", StringComparison.Ordinal) && AuditArchives.OwnerOf(name) is { } owner && !known.Contains(owner))))
            .Order(StringComparer.Ordinal);
        return [.. archives];
    }

    /// <summary>
    /// Gets every key that opens an organization's files.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The keys, the current one first.</returns>
    /// <exception cref="OrganizationKeyMissingException">When the registry holds no key of the organization.</exception>
    internal FileKeyRing RingOf(Organization organization)
    {
        var current = Of(organization);
        return organization.PreviousFileKey is { } previous ? new FileKeyRing(current, Unprotect(organization.Id, previous)) : new FileKeyRing(current);
    }

    /// <summary>
    /// Gets the key a new file of an organization is written with: the registry's (at most a minute old), not the one the
    /// unit of work was entered with — a request may have begun long before its file is written (a slow upload), and a file
    /// written with a key that was changed meanwhile would keep the previous key from being removed.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    internal async Task<byte[]> CurrentOfAsync(Organization organization, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var stored = scope.ServiceProvider.GetService<OrganizationRegistry>() is { } registry ? await registry.FindAsync(organization.Id, cancellationToken) : null;

        // One the registry does not hold yet (a creation under way) is the unit of work's.
        return Of(stored?.FileKey is null ? organization : stored);
    }

    /// <summary>
    /// Gets the keys that open one file of an organization: those the unit of work knows, or — when the file names another
    /// one, changed since this server read the registry — those the registry holds now.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="file">The file (seekable).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys.</returns>
    internal async Task<FileKeyRing> RingForAsync(Organization organization, Stream file, CancellationToken cancellationToken)
    {
        var known = RingOf(organization);
        if (EncryptedFile.KeyIdOf(file) is not { } id || known.Holds(id))
        {
            return known;
        }

        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        return await master.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == organization.Id, cancellationToken) is { } stored ? RingOf(stored) : known;
    }

    /// <summary>
    /// Gets the keys that open one file of the platform, read again when the file names one this server does not know.
    /// </summary>
    /// <param name="file">The file (seekable).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys.</returns>
    internal async Task<FileKeyRing> PlatformRingForAsync(Stream file, CancellationToken cancellationToken)
    {
        var known = await GetPlatformRingAsync(cancellationToken);
        if (EncryptedFile.KeyIdOf(file) is not { } id || known.Holds(id))
        {
            return known;
        }

        ForgetPlatformKeys();
        return await GetPlatformRingAsync(cancellationToken);
    }

    /// <summary>
    /// Makes sure an object just stored has its owner's current key. In a folder a change of the key sees the files being
    /// written (their temporary names); an object is invisible until it is whole, so its writer looks instead: when the key
    /// was changed since, the object is written again with the new one. A change that begins after this look lists the object.
    /// </summary>
    /// <param name="files">Where the files are.</param>
    /// <param name="name">The object's name.</param>
    /// <param name="binding">What it is stored as.</param>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="used">The key it was written with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task EnsureCurrentAsync(BlobStores files, string name, string binding, Guid? organization, byte[] used, CancellationToken cancellationToken)
    {
        if (files.Objects is not { } objects)
        {
            return;
        }

        try
        {
            while (await ReadCurrentAsync(organization, cancellationToken) is { } current && !CryptographicOperations.FixedTimeEquals(current, used))
            {
                await using (var source = await objects.OpenReadAsync(name, cancellationToken) ?? throw new FileNotFoundException("The stored file does not exist.", name))
                {
                    // The change itself may have reached the object first; the key it was written with may be forgotten already.
                    var ring = new FileKeyRing(current, used);
                    if (EncryptedFile.KeyIdOf(source) is { } id && !ring.IsCurrent(id))
                    {
                        await using var content = EncryptedFile.Read(source, ring, binding);
                        await objects.WriteAsync(name, replace: true, (target, token) => EncryptedFile.EncryptAsync(content, target, current, binding, token), cancellationToken);
                    }
                }

                used = current;
            }
        }
        catch
        {
            // Its caller learns that nothing was stored.
            try
            {
                await objects.DeleteAsync(name, CancellationToken.None);
            }
            catch (IOException)
            {
                // No row will name it; the first failure counts.
            }

            throw;
        }
    }

    /// <summary>
    /// Forgets the platform's keys in memory: the next use reads them again (they were changed).
    /// </summary>
    internal void ForgetPlatformKeys() => _platform = null;

    /// <summary>
    /// Gets every key that opens the platform's files, creating the first one (<see cref="GetPlatformKeyAsync"/>).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys, the current one first.</returns>
    internal async Task<FileKeyRing> GetPlatformRingAsync(CancellationToken cancellationToken)
    {
        if (_platform is { } known && timeProvider.GetUtcNow() < known.Expires)
        {
            return known.Ring;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_platform is { } again && timeProvider.GetUtcNow() < again.Expires)
            {
                return again.Ring;
            }

            await using var scope = scopes.CreateAsyncScope();
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var rows = await master.PlatformSecrets.AsNoTracking()
                .Where(static s => s.Name == PlatformSecret.FileKeysName || s.Name == PlatformSecret.PreviousFileKeysName)
                .ToListAsync(cancellationToken);
            var stored = rows.Find(static s => s.Name == PlatformSecret.FileKeysName);
            if (stored is null)
            {
                if (await FindTracesAsync(scope.ServiceProvider, master, cancellationToken) is { Count: > 0 } traces)
                {
                    throw new PlatformKeyMissingException(traces);
                }

                var key = EncryptedFile.NewKey();
                master.PlatformSecrets.Add(new PlatformSecret(PlatformSecret.FileKeysName, secrets.ProtectFileKey(OrganizationSecrets.Platform, key), timeProvider.GetUtcNow()));

                // Written with the key, in its save.
                scope.ServiceProvider.GetRequiredService<IAuditLogger>().Add(
                    AuditActions.PlatformKeyCreated,
                    nameof(PlatformSecret),
                    PlatformSecret.FileKeysName,
                    "Створено ключ файлів платформи (звернення до підтримки, зображення, журнали аудиту видалених організацій): у майстер-базі його не було, і жодного файла чи архіву, зашифрованого попереднім, не знайдено",
                    AuditTrail.Platform);
                try
                {
                    await master.SaveChangesAsync(cancellationToken);
                    return Keep(new FileKeyRing(key));
                }
                catch (DbUpdateException)
                {
                    // Another server created it first: use theirs.
                    master.ChangeTracker.Clear();
                    stored = await master.PlatformSecrets.AsNoTracking().FirstAsync(static s => s.Name == PlatformSecret.FileKeysName, cancellationToken);
                }
            }

            var current = secrets.UnprotectFileKey(OrganizationSecrets.Platform, stored.Value);
            return Keep(TryUnprotectPlatform(rows.Find(static s => s.Name == PlatformSecret.PreviousFileKeysName)) is { } previous ? new FileKeyRing(current, previous) : new FileKeyRing(current));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// What shows that the platform had a key of its files before (review R5-V07): a file in the platform's folder of the
    /// private storage, an archive of the audit trail written with it — the platform's own (<c>platform-before-…</c>),
    /// the trail a deleted organization left (<c>…-deleted-…</c>) or an operator's archive of an organization the registry
    /// no longer holds (given to the platform when it was deleted) —, an image of the platform's media or a row a module
    /// keeps of a platform file (<see cref="IPlatformFileReferences"/>).
    /// </summary>
    /// <param name="services">The services of the scope.</param>
    /// <param name="master">The master database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A description of each trace found (empty: none).</returns>
    internal async Task<List<string>> FindTracesAsync(IServiceProvider services, MasterDbContext master, CancellationToken cancellationToken)
    {
        List<string> traces = [];
        var folder = StorageOptions.PlatformFolder(StorageOptions.RootOf(storage.Value, environment));
        if (Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).FirstOrDefault(static f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) is { } file)
        {
            traces.Add($"the platform's files in {folder} (for example {file})");
        }

        if (stores?.Objects is { } objects)
        {
            await foreach (var found in objects.ListAsync(BlobNames.Platform, cancellationToken))
            {
                if (!BlobNames.IsTemporary(found.Name))
                {
                    traces.Add($"the platform's files in {objects.AddressOf(BlobNames.Platform)} (for example {found.Name})");
                    break;
                }
            }
        }

        var archives = AuditArchives.FolderOf(organizations.Value, environment);
        if (await PlatformArchivesAsync(master, archives, cancellationToken) is [var archive, ..])
        {
            traces.Add($"the audit archives of the platform in {archives} (for example {Path.GetFileName(archive)})");
        }

        if (await master.MediaFiles.AnyAsync(cancellationToken))
        {
            traces.Add("images in the master database (media_files)");
        }

        foreach (var references in services.GetServices<IPlatformFileReferences>())
        {
            if (await references.DescribeAsync(cancellationToken) is { } described)
            {
                traces.Add(described);
            }
        }

        return traces;
    }

    /// <summary>
    /// Reads the current key of an owner from the master database, past what is kept in memory.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key, or <see langword="null"/> for an organization the registry does not hold (yet).</returns>
    private async Task<byte[]?> ReadCurrentAsync(Guid? organization, CancellationToken cancellationToken)
    {
        if (organization is not { } id)
        {
            ForgetPlatformKeys();
            return await GetPlatformKeyAsync(cancellationToken);
        }

        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        return await master.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, cancellationToken) is { FileKey: not null } stored ? Of(stored) : null;
    }

    /// <summary>
    /// Keeps the platform's keys in memory for a while.
    /// </summary>
    /// <param name="ring">The keys.</param>
    /// <returns>The same keys.</returns>
    private FileKeyRing Keep(FileKeyRing ring)
    {
        _platform = new PlatformKeys(ring, timeProvider.GetUtcNow() + PlatformLifetime);
        return ring;
    }

    /// <summary>
    /// Decrypts the platform's previous key. One that does not decrypt opens nothing and is left out: the application role
    /// may add rows of secrets, and such a row must not take the current key's files away.
    /// </summary>
    /// <param name="secret">The row, if there is one.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    private byte[]? TryUnprotectPlatform(PlatformSecret? secret)
    {
        try
        {
            return secret is null ? null : secrets.UnprotectFileKey(OrganizationSecrets.Platform, secret.Value);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Decrypts a key of an organization once.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="stored">The key as the registry keeps it.</param>
    /// <returns>The key.</returns>
    private byte[] Unprotect(Guid organization, string stored)
        => _organizations.GetOrAdd(stored, static (value, state) => state.Secrets.UnprotectFileKey(OrganizationSecrets.OwnerOf(state.Id), value), (Secrets: secrets, Id: organization));

    /// <summary>
    /// The platform's keys as read from the master database.
    /// </summary>
    /// <param name="Ring">The keys.</param>
    /// <param name="Expires">When they are read again.</param>
    private sealed record PlatformKeys(FileKeyRing Ring, DateTimeOffset Expires);
}
