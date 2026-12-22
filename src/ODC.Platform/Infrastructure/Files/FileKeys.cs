using System.Collections.Concurrent;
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
/// decrypted in memory once used. The platform's key is created the first time it is needed — the start asks for it —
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
public sealed class FileKeys(
    IServiceScopeFactory scopes,
    OrganizationSecrets secrets,
    IOptions<StorageOptions> storage,
    IOptions<OrganizationOptions> organizations,
    IHostEnvironment environment,
    TimeProvider timeProvider) : IDisposable
{
    /// <summary>
    /// The decrypted keys of organizations by their encrypted form (a new key is a new entry).
    /// </summary>
    private readonly ConcurrentDictionary<string, byte[]> _organizations = new(StringComparer.Ordinal);

    /// <summary>
    /// Serializes the creation of the platform's key.
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// The decrypted key of the platform.
    /// </summary>
    private byte[]? _platform;

    /// <summary>
    /// Gets the key of an organization's files.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The key.</returns>
    /// <exception cref="OrganizationKeyMissingException">When the registry holds no key of the organization: every
    /// organization gets one as it is registered, so a missing one was lost, and none is made in its place.</exception>
    public byte[] Of(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var stored = organization.FileKey ?? throw new OrganizationKeyMissingException(organization.Code, organization.Id);
        return _organizations.GetOrAdd(stored, static (value, state) => state.Secrets.UnprotectFileKey(OrganizationSecrets.OwnerOf(state.Id), value), (Secrets: secrets, organization.Id));
    }

    /// <summary>
    /// Gets the key of the platform's files, creating it the first time — unless something shows it existed (review
    /// R5-V07).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    /// <exception cref="PlatformKeyMissingException">When the master database holds no key but files, archives or rows
    /// of the platform encrypted with one exist.</exception>
    public async Task<byte[]> GetPlatformKeyAsync(CancellationToken cancellationToken)
    {
        if (_platform is { } known)
        {
            return known;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_platform is { } again)
            {
                return again;
            }

            await using var scope = scopes.CreateAsyncScope();
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var stored = await master.PlatformSecrets.AsNoTracking().FirstOrDefaultAsync(static s => s.Name == PlatformSecret.FileKeysName, cancellationToken);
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
                    return _platform = key;
                }
                catch (DbUpdateException)
                {
                    // Another server created it first: use theirs.
                    master.ChangeTracker.Clear();
                    stored = await master.PlatformSecrets.AsNoTracking().FirstAsync(static s => s.Name == PlatformSecret.FileKeysName, cancellationToken);
                }
            }

            return _platform = secrets.UnprotectFileKey(OrganizationSecrets.Platform, stored.Value);
        }
        finally
        {
            _gate.Release();
        }
    }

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
    /// trails deleted organizations left (<c>…-deleted-…</c>), what was rescued of a damaged archive of one
    /// (<c>….partial.jsonl.odc</c>) and the operator's archives of an organization the registry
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
                    || name.EndsWith(AuditArchives.PartialExtension, StringComparison.Ordinal)
                    || (name.Contains("-before-", StringComparison.Ordinal) && AuditArchives.OwnerOf(name) is { } owner && !known.Contains(owner))))
            .Order(StringComparer.Ordinal);
        return [.. archives];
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
}
