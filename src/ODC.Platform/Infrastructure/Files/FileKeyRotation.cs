using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): writes every file of an owner again with its new key

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Changes the key of an organization's files or of the platform's (audit finding DB-12; the operator's
/// <c>rotate-file-key CODE|platform|--all</c>) while the cabinet works. The change has two halves, each safe to repeat:
/// <list type="number">
/// <item><see cref="BeginAsync"/> makes a new key current and keeps the previous one beside it (one save as the master's
/// owner, audited), then writes every file and audit archive of that owner again with the new key: a copy beside the
/// file, read back and compared, then renamed over it. One that has a previous key already goes on with that change.</item>
/// <item><see cref="FinishAsync"/> waits until every server uses the new key (<see cref="Settle"/>), writes again what was
/// written with the previous one meanwhile, reads the beginning of every other file with the new key, and only when nothing
/// failed and nobody is still writing a file with the previous key forgets that key (audited).</item>
/// </list>
/// A crash at any moment leaves both keys in the registry and every file whole under one of them, since each names its key
/// (<see cref="EncryptedFile"/>): the command run again goes on. A file that does not read keeps the previous key until the
/// operator repairs it from a backup or moves it away: a key is never given up for a file it may still open.
/// The organization's lifecycle lock and the lock of its trail's archives are held during the work, not during the wait.
/// </summary>
/// <param name="scopes">Creates the scopes of the master database.</param>
/// <param name="keys">The keys of the files.</param>
/// <param name="secrets">Encrypts the platform's keys.</param>
/// <param name="master">The master database's accounts (the keys are written as its owner).</param>
/// <param name="archives">The audit archives (their folder and lock).</param>
/// <param name="backups">Finishes a restore an ended process left.</param>
/// <param name="registry">The registry of organizations in memory.</param>
/// <param name="storage">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="stores">Where the files are (null: the private folder); an object is written again by
/// <see cref="RewriteObjectAsync"/>, the audit archives stay in their folder either way.</param>
public sealed class FileKeyRotation(
    IServiceScopeFactory scopes,
    FileKeys keys,
    OrganizationSecrets secrets,
    MasterDatabase master,
    AuditArchives archives,
    OrganizationBackups backups,
    OrganizationRegistry registry,
    IOptions<StorageOptions> storage,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    BlobStores? stores = null)
{
    /// <summary>
    /// How long after a change of a key a server may still begin a file with the previous one: it keeps the registry and
    /// the platform's keys in memory for a minute (<see cref="FileKeys.PlatformLifetime"/>).
    /// </summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromMinutes(3);

    /// <summary>
    /// What the entry of a finished change adds (review R5-C05): the keys live in the master alone, so an earlier backup of
    /// it opens no file written since.
    /// </summary>
    private const string BackupAdvice = "Попередні резервні копії платформи нового ключа не мають: потрібна нова";

    /// <summary>
    /// The end of the name of a file's copy with the new key.
    /// </summary>
    private const string CopySuffix = BlobNames.RekeySuffix;

    /// <summary>
    /// How long a temporary file of the previous key counts as still being written.
    /// </summary>
    private static readonly TimeSpan WritingTime = TimeSpan.FromHours(1);

    /// <summary>
    /// Gives the files of an owner a new key, or goes on with a change under way, and writes them again.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done (never completed: <see cref="FinishAsync"/> follows).</returns>
    /// <exception cref="InvalidOperationException">When the organization is gone or neither active nor suspended.</exception>
    public async Task<FileKeyRotationReport> BeginAsync(Guid? organization, CancellationToken cancellationToken)
    {
        await using var work = await MasterLocks.TakeAsync(master.OwnerConnectionString, LockOf(organization), Timeout.InfiniteTimeSpan, cancellationToken);
        await using var trail = await archives.LockTrailAsync(organization, Timeout.InfiniteTimeSpan, cancellationToken);
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLogger>();
        var now = timeProvider.GetUtcNow();
        FileKeyRing ring;
        if (organization is { } id)
        {
            var stored = await ReadAsync(context, id, cancellationToken);

            // Before anything is written again: a restore cut off between its database and its files is finished first.
            await backups.SettleInterruptedRestoreAsync(stored, work, cancellationToken);
            if (stored.PreviousFileKey is null)
            {
                stored.BeginFileKeyChange(keys.NewFor(id), now);
                audit.Add(AuditActions.FileKeyAdded, nameof(Organization), id.ToString(), $"Файли організації {stored.Code} «{stored.Name}» отримали новий ключ; попередній діє, доки їх не перешифровано", AuditTrail.Platform);
                await master.SaveAsOwnerAsync(context, cancellationToken);
                registry.Invalidate();
            }

            ring = keys.RingOf(stored);
        }
        else
        {
            // Creates the first key of a platform that has none yet, or refuses when it was lost.
            await keys.GetPlatformKeyAsync(cancellationToken);
            var rows = await ReadPlatformAsync(context, cancellationToken);
            if (rows.Previous is null)
            {
                context.PlatformSecrets.Add(new PlatformSecret(PlatformSecret.PreviousFileKeysName, rows.Current.Value, now));
                rows.Current.Replace(secrets.ProtectFileKey(OrganizationSecrets.Platform, EncryptedFile.NewKey()), now);
                audit.Add(AuditActions.FileKeyAdded, nameof(PlatformSecret), PlatformSecret.FileKeysName, "Файли платформи отримали новий ключ; попередній діє, доки їх не перешифровано", AuditTrail.Platform);
                await master.SaveAsOwnerAsync(context, cancellationToken);
            }

            keys.ForgetPlatformKeys();
            ring = await RequirePlatformRingAsync(cancellationToken);
        }

        var (rewritten, failures) = await SweepAsync(organization, ring, verify: false, cancellationToken);
        return new FileKeyRotationReport(false, rewritten, failures);
    }

    /// <summary>
    /// Finishes the change of an owner's key: nothing may be left that only the previous key opens.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done: completed when the previous key is gone (also when none was left before), otherwise with
    /// what keeps it.</returns>
    /// <exception cref="InvalidOperationException">When the organization is gone or neither active nor suspended.</exception>
    public async Task<FileKeyRotationReport> FinishAsync(Guid? organization, CancellationToken cancellationToken)
    {
        await WaitAsync(organization, cancellationToken);
        await using var work = await MasterLocks.TakeAsync(master.OwnerConnectionString, LockOf(organization), Timeout.InfiniteTimeSpan, cancellationToken);
        await using var trail = await archives.LockTrailAsync(organization, Timeout.InfiniteTimeSpan, cancellationToken);
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLogger>();
        Organization? stored = null;
        PlatformSecret? previous = null;
        FileKeyRing ring;
        if (organization is { } id)
        {
            stored = await ReadAsync(context, id, cancellationToken);
            if (stored.PreviousFileKey is null)
            {
                return new FileKeyRotationReport(true, 0, []);
            }

            await backups.SettleInterruptedRestoreAsync(stored, work, cancellationToken);
            ring = keys.RingOf(stored);
        }
        else
        {
            previous = (await ReadPlatformAsync(context, cancellationToken)).Previous;
            if (previous is null)
            {
                return new FileKeyRotationReport(true, 0, []);
            }

            keys.ForgetPlatformKeys();
            ring = await RequirePlatformRingAsync(cancellationToken);
        }

        // The files being written first: one that gets its name after this look is not of the previous key.
        var writing = FindFilesBeingWritten(organization, ring);
        var (rewritten, failures) = await SweepAsync(organization, ring, verify: true, cancellationToken);
        failures.AddRange(writing);
        if (failures.Count > 0)
        {
            return new FileKeyRotationReport(false, rewritten, failures);
        }

        await work!.EnsureHeldAsync(cancellationToken);
        await trail!.EnsureHeldAsync(cancellationToken);
        if (stored is not null)
        {
            stored.CompleteFileKeyChange();
            audit.Add(AuditActions.FileKeyRetired, nameof(Organization), stored.Id.ToString(), $"Усі файли організації {stored.Code} «{stored.Name}» читаються новим ключем; попередній ключ вилучено. {BackupAdvice}", AuditTrail.Platform);
        }
        else
        {
            context.PlatformSecrets.Remove(previous!);
            audit.Add(AuditActions.FileKeyRetired, nameof(PlatformSecret), PlatformSecret.FileKeysName, $"Усі файли платформи читаються новим ключем; попередній ключ вилучено. {BackupAdvice}", AuditTrail.Platform);
        }

        await master.SaveAsOwnerAsync(context, cancellationToken);
        registry.Invalidate();
        keys.ForgetPlatformKeys();
        return new FileKeyRotationReport(true, rewritten, []);
    }

    /// <summary>
    /// Deletes a stored file for good while its key may be being changed: the copy with the new key, the file, and both
    /// once more. A copy renamed over the file between the two is deleted by the second round, and one written after it
    /// finds no file to replace.
    /// </summary>
    /// <param name="path">The file (nothing happens when it is not there).</param>
    internal static void DeleteFile(string path)
    {
        if (!Directory.Exists(Path.GetDirectoryName(path)))
        {
            return;
        }

        for (var round = 0; round < 2; round++)
        {
            File.Delete(path + CopySuffix);
            File.Delete(path);
        }
    }

    /// <summary>
    /// Writes one file again with its owner's current key, unless it has it already.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="binding">What it is stored as.</param>
    /// <param name="ring">The owner's keys.</param>
    /// <param name="verify">Whether a file that names the current key is opened with it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when it was written again.</returns>
    /// <exception cref="CryptographicException">When none of the keys opens it whole.</exception>
    internal static async Task<bool> RewriteAsync(string path, string binding, FileKeyRing ring, bool verify, CancellationToken cancellationToken)
    {
        var temporary = path + CopySuffix;
        try
        {
            byte[] written;
            var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous);
            await using (source)
            {
                var id = EncryptedFile.KeyIdOf(source) ?? throw new CryptographicException("It is no encrypted file of the cabinet.");
                await using var content = EncryptedFile.Read(source, ring, binding);
                if (ring.IsCurrent(id))
                {
                    if (verify)
                    {
                        // Opens the first chunk, which only the right key does (an empty file has one too).
                        _ = await content.ReadAsync(new byte[1].AsMemory(), cancellationToken);
                    }

                    return false;
                }

                await using var target = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous);
                using var writer = EncryptedFile.Write(target, ring.Current, binding);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[EncryptedFile.ChunkSize];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    await writer.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                await writer.CompleteAsync(cancellationToken);
                await target.FlushAsync(cancellationToken);
                target.Flush(flushToDisk: true);
                written = hash.GetHashAndReset();
            }

            await using (var copy = EncryptedFile.Read(new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous), ring.Current, binding))
            {
                if (!(await SHA256.HashDataAsync(copy, cancellationToken)).AsSpan().SequenceEqual(written))
                {
                    throw new CryptographicException("Its copy with the new key does not read back as written; the file is kept.");
                }
            }

            // The moment of the upload stays (the cleanup of images without a row goes by it).
            File.SetLastWriteTimeUtc(temporary, File.GetLastWriteTimeUtc(path));

            // Deleted meanwhile: it does not come back (DeleteFile).
            if (!File.Exists(path))
            {
                return false;
            }

            DurableMoves.MoveFile(temporary, path, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// Writes one object again with its owner's current key, unless it has it already: a copy beside it, read back and
    /// compared, then copied over it by the storage, which replaces an object whole or not at all. An object deleted
    /// meanwhile does not come back (<see cref="S3BlobStore.DeleteAsync"/> deletes the copy between two deletions).
    /// </summary>
    /// <param name="objects">The object storage.</param>
    /// <param name="name">The object.</param>
    /// <param name="binding">What it is stored as.</param>
    /// <param name="ring">The owner's keys.</param>
    /// <param name="verify">Whether an object that names the current key is opened with it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when it was written again.</returns>
    /// <exception cref="CryptographicException">When none of the keys opens it whole.</exception>
    internal static async Task<bool> RewriteObjectAsync(S3BlobStore objects, string name, string binding, FileKeyRing ring, bool verify, CancellationToken cancellationToken)
    {
        var copy = name + CopySuffix;
        await using (var source = await objects.OpenReadAsync(name, cancellationToken) ?? throw new FileNotFoundException("The stored file does not exist.", name))
        {
            var id = EncryptedFile.KeyIdOf(source) ?? throw new CryptographicException("It is no encrypted file of the cabinet.");
            await using var content = EncryptedFile.Read(source, ring, binding);
            if (ring.IsCurrent(id))
            {
                if (verify)
                {
                    // Opens the first chunk, which only the right key does (an empty file has one too).
                    _ = await content.ReadAsync(new byte[1].AsMemory(), cancellationToken);
                }

                return false;
            }

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await objects.WriteAsync(
                copy,
                replace: true,
                async (target, token) =>
                {
                    using var writer = EncryptedFile.Write(target, ring.Current, binding);
                    var buffer = new byte[EncryptedFile.ChunkSize];
                    int read;
                    while ((read = await content.ReadAsync(buffer, token)) > 0)
                    {
                        hash.AppendData(buffer, 0, read);
                        await writer.WriteAsync(buffer.AsMemory(0, read), token);
                    }

                    await writer.CompleteAsync(token);
                },
                cancellationToken);
            await using var written = EncryptedFile.Read(await objects.OpenReadAsync(copy, cancellationToken) ?? throw new FileNotFoundException("The stored file does not exist.", copy), ring.Current, binding);
            if (!(await SHA256.HashDataAsync(written, cancellationToken)).AsSpan().SequenceEqual(hash.GetHashAndReset()))
            {
                await objects.RemoveAsync(copy, cancellationToken);
                throw new CryptographicException("Its copy with the new key does not read back as written; the file is kept.");
            }
        }

        if (await objects.FindAsync(name, cancellationToken) is null)
        {
            await objects.RemoveAsync(copy, cancellationToken);
            return false;
        }

        // From here to the end nothing is cancelled: the look after the copy decides whether the object was deleted.
        await objects.CopyAsync(copy, name, CancellationToken.None);
        if (await objects.FindAsync(copy, CancellationToken.None) is null)
        {
            await objects.RemoveAsync(name, CancellationToken.None);
            return false;
        }

        await objects.RemoveAsync(copy, CancellationToken.None);
        return true;
    }

    /// <summary>
    /// The objects of an owner that none of its keys opens (<see cref="FindUnreadableAsync"/>).
    /// </summary>
    /// <param name="objects">The object storage.</param>
    /// <param name="prefix">What the names of the owner's files begin with.</param>
    /// <param name="ring">The owner's keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their addresses.</returns>
    internal static async Task<List<string>> FindUnreadableObjectsAsync(S3BlobStore objects, string prefix, FileKeyRing ring, CancellationToken cancellationToken)
    {
        List<string> unreadable = [];
        await foreach (var file in objects.ListAsync(prefix, cancellationToken))
        {
            if (BlobNames.IsTemporary(file.Name))
            {
                continue;
            }

            try
            {
                if (await objects.OpenReadAsync(file.Name, cancellationToken) is { } source)
                {
                    await using var content = EncryptedFile.Read(source, ring, BindingOf(file.Name[prefix.Length..]));
                    _ = await content.ReadAsync(new byte[1].AsMemory(), cancellationToken);
                }
            }
            catch (CryptographicException)
            {
                // A storage that does not answer fails the backup instead: it says nothing about the file.
                unreadable.Add(objects.AddressOf(file.Name));
            }
        }

        return unreadable;
    }

    /// <summary>
    /// The files of an owner that none of its keys opens (review R5-C04): the beginning of each is read, which only the
    /// right key does. One that cannot be read at all — its permissions, a failing disk — is named with the reason (review
    /// R5-D07): it says nothing about the keys, and called a file without a key it sent the operator after the wrong cause.
    /// </summary>
    /// <param name="folder">The owner's folder (it may not exist).</param>
    /// <param name="ring">The owner's keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their paths, each with the reason when it is not the key.</returns>
    internal static async Task<List<string>> FindUnreadableAsync(string folder, FileKeyRing ring, CancellationToken cancellationToken)
    {
        List<string> unreadable = [];
        foreach (var path in FilesIn(folder, "*", SearchOption.AllDirectories).Where(static file => !file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var content = EncryptedFile.Read(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous), ring, BindingOf(folder, path));
                _ = await content.ReadAsync(new byte[1].AsMemory(), cancellationToken);
            }
            catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
            {
                // One deleted meanwhile is no failure.
                if (File.Exists(path))
                {
                    unreadable.Add(exception is CryptographicException ? path : $"{path} (could not be read: {exception.Message})");
                }
            }
        }

        return unreadable;
    }

    /// <summary>
    /// What a file of an owner is stored as: its storage key, or the image it is.
    /// </summary>
    /// <param name="folder">The owner's folder.</param>
    /// <param name="path">The file.</param>
    /// <returns>The binding of its encryption.</returns>
    private static string BindingOf(string folder, string path) => BindingOf(Path.GetRelativePath(folder, path).Replace('\\', '/'));

    /// <summary>
    /// What a file of an owner is stored as, by its name among the owner's files.
    /// </summary>
    /// <param name="relative">The name.</param>
    /// <returns>The binding of its encryption.</returns>
    private static string BindingOf(string relative)
    {
        // LocalMediaStorage spreads the images over folders their binding does not name; only the platform has images.
        return relative.StartsWith("media/", StringComparison.Ordinal) ? "media/" + relative[(relative.LastIndexOf('/') + 1)..] : relative;
    }

    /// <summary>
    /// The lock of the work on an owner's key: the organization's lifecycle lock, or the platform's own.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <returns>The name of the lock.</returns>
    private static string LockOf(Guid? organization) => organization is { } id ? MasterLocks.LifecycleOf(id) : MasterLocks.PlatformFiles;

    /// <summary>
    /// Reads an organization whose key may be changed.
    /// </summary>
    /// <param name="context">The master database.</param>
    /// <param name="id">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization (tracked).</returns>
    private static async Task<Organization> ReadAsync(MasterDbContext context, Guid id, CancellationToken cancellationToken)
    {
        var organization = await context.Organizations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) ?? throw new InvalidOperationException("The organization is gone (deleted meanwhile).");
        return organization.State is OrganizationState.Active or OrganizationState.Suspended
            ? organization
            : throw new InvalidOperationException($"The organization {organization.Code} is {organization.State}: only an active or suspended one gets a new file key.");
    }

    /// <summary>
    /// Reads the rows of the platform's keys.
    /// </summary>
    /// <param name="context">The master database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The current key and the previous one, if a change is under way (tracked).</returns>
    private static async Task<(PlatformSecret Current, PlatformSecret? Previous)> ReadPlatformAsync(MasterDbContext context, CancellationToken cancellationToken)
        => (await context.PlatformSecrets.FirstAsync(static s => s.Name == PlatformSecret.FileKeysName, cancellationToken),
            await context.PlatformSecrets.FirstOrDefaultAsync(static s => s.Name == PlatformSecret.PreviousFileKeysName, cancellationToken));

    /// <summary>
    /// Writes an audit archive again when it is of one of the owner's other keys. The folder holds everybody's archives,
    /// so the key an archive names — or, in an older one that names none, the key that opens it — tells whose it is.
    /// </summary>
    /// <param name="archive">The archive.</param>
    /// <param name="ring">The owner's keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when it was written again.</returns>
    /// <exception cref="CryptographicException">When a key of the owner opens it but does not read it whole.</exception>
    private static async Task<bool> RewriteArchiveAsync(string archive, FileKeyRing ring, CancellationToken cancellationToken)
    {
        byte[]? id;
        await using (var opened = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            id = EncryptedFile.KeyIdOf(opened);
        }

        // Another owner's, or nothing the cabinet can tell the owner of.
        if (id is null || ring.IsCurrent(id) || !ring.Holds(id))
        {
            return false;
        }

        return await AuditArchives.ReEncryptAsync(archive, ring, ring.Current, cancellationToken) switch
        {
            ArchiveAdoption.Adopted => true,
            ArchiveAdoption.Damaged => throw new CryptographicException("The archive opens but does not read to its end (truncated or damaged)."),
            _ when id.Length == 0 => false,
            _ => throw new CryptographicException("The archive names the previous key but does not open with it (damaged at its beginning)."),
        };
    }

    /// <summary>
    /// Writes the objects of an owner again with its current key, one after another; what an ended process left of a copy
    /// goes (nobody else makes one: the caller holds the owner's lock).
    /// </summary>
    /// <param name="objects">The object storage.</param>
    /// <param name="prefix">What the names of the owner's files begin with.</param>
    /// <param name="ring">The owner's keys.</param>
    /// <param name="verify">Whether objects that name the current key are opened with it.</param>
    /// <param name="failures">Where the failures are added.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were written again.</returns>
    private static async Task<int> SweepObjectsAsync(S3BlobStore objects, string prefix, FileKeyRing ring, bool verify, List<string> failures, CancellationToken cancellationToken)
    {
        var rewritten = 0;
        await foreach (var file in objects.ListAsync(prefix, cancellationToken))
        {
            try
            {
                if (BlobNames.IsTemporary(file.Name))
                {
                    await objects.RemoveAsync(file.Name, cancellationToken);
                }
                else if (await RewriteObjectAsync(objects, file.Name, BindingOf(file.Name[prefix.Length..]), ring, verify, cancellationToken))
                {
                    rewritten++;
                }
            }
            catch (FileNotFoundException)
            {
                // Deleted meanwhile.
            }
            catch (Exception exception) when (exception is CryptographicException or IOException)
            {
                failures.Add($"{objects.AddressOf(file.Name)}: {exception.Message}");
            }
        }

        return rewritten;
    }

    /// <summary>
    /// The files of a folder that may not exist.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="pattern">Their names.</param>
    /// <param name="depth">Whether its subfolders count.</param>
    /// <returns>Their paths.</returns>
    private static IEnumerable<string> FilesIn(string folder, string pattern, SearchOption depth)
        => Directory.Exists(folder) ? Directory.EnumerateFiles(folder, pattern, depth) : [];

    /// <summary>
    /// The platform's keys while they are being changed. The readers do without a previous key that does not decrypt
    /// (<see cref="FileKeys"/>); its files would then only fail one by one, so the change says what is wrong.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys.</returns>
    private async Task<FileKeyRing> RequirePlatformRingAsync(CancellationToken cancellationToken)
    {
        var ring = await keys.GetPlatformRingAsync(cancellationToken);
        return ring.Keys.Count > 1
            ? ring
            : throw new InvalidOperationException($"The previous key of the platform's files (platform_secrets, {PlatformSecret.PreviousFileKeysName}) does not decrypt with this installation's Data Protection keys.");
    }

    /// <summary>
    /// Waits until no server begins a file with the previous key any more.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task WaitAsync(Guid? organization, CancellationToken cancellationToken)
    {
        DateTimeOffset? changed;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            changed = organization is { } id
                ? await context.Organizations.Where(o => o.Id == id && o.PreviousFileKey != null).Select(static o => o.FileKeyChangedAt).FirstOrDefaultAsync(cancellationToken)
                : await context.PlatformSecrets.Where(static s => s.Name == PlatformSecret.PreviousFileKeysName).Select(static s => (DateTimeOffset?)s.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        }

        if (changed is { } moment && moment + Settle - timeProvider.GetUtcNow() is { Ticks: > 0 } left)
        {
            // Never longer than the whole pause, whatever the clocks of two machines say.
            await Task.Delay(left < Settle ? left : Settle, timeProvider, cancellationToken);
        }
    }

    /// <summary>
    /// Writes the files and archives of an owner again with its current key; one that fails is named and the others go on.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="ring">The owner's keys.</param>
    /// <param name="verify">Whether files that name the current key are opened with it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were written again, and what failed.</returns>
    private async Task<(int Rewritten, List<string> Failures)> SweepAsync(Guid? organization, FileKeyRing ring, bool verify, CancellationToken cancellationToken)
    {
        var rewritten = 0;
        List<string> failures = [];
        if (stores?.Objects is { } objects)
        {
            rewritten = await SweepObjectsAsync(objects, BlobNames.PrefixOf(organization), ring, verify, failures, cancellationToken);
        }

        // With an object storage the folder may still hold what was copied from it (storage copy): it is left as it is.
        var folder = FolderOf(organization);
        foreach (var path in FilesIn(stores?.IsFolder == false ? string.Empty : folder, "*", SearchOption.AllDirectories).Where(static file => !file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (await RewriteAsync(path, BindingOf(folder, path), ring, verify, cancellationToken))
                {
                    rewritten++;
                }
            }
            catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
            {
                // One deleted meanwhile is no failure.
                if (File.Exists(path))
                {
                    failures.Add($"{path}: {exception.Message}");
                }
            }
        }

        foreach (var archive in FilesIn(archives.Folder, "*" + AuditArchives.Extension, SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (await RewriteArchiveAsync(archive, ring, cancellationToken))
                {
                    rewritten++;
                }
            }
            catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                failures.Add($"{archive}: {exception.Message}");
            }
        }

        return (rewritten, failures);
    }

    /// <summary>
    /// The files somebody may still be writing with a previous key: they get their names once they are whole.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="ring">The owner's keys.</param>
    /// <returns>What each is.</returns>
    private List<string> FindFilesBeingWritten(Guid? organization, FileKeyRing ring)
    {
        List<string> writing = [];
        var recent = timeProvider.GetUtcNow().UtcDateTime - WritingTime;
        var candidates = FilesIn(FolderOf(organization), "*.tmp", SearchOption.AllDirectories)
            .Concat(FilesIn(archives.Folder, "*.tmp", SearchOption.TopDirectoryOnly))
            .Where(file => !file.EndsWith(CopySuffix, StringComparison.Ordinal) && File.GetLastWriteTimeUtc(file) > recent);
        foreach (var file in candidates)
        {
            try
            {
                using var opened = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

                // Its beginning may not have reached the disk yet: then nothing tells its key.
                if (EncryptedFile.KeyIdOf(opened) is { } id && (ring.IsCurrent(id) || !ring.Holds(id)))
                {
                    continue;
                }
            }
            catch (FileNotFoundException)
            {
                // It got its name (the sweep reads it) or was given up.
                continue;
            }
            catch (IOException)
            {
                // Its writer lets nobody else open it (Windows).
            }

            writing.Add($"{file}: still being written, perhaps with the previous key; run the command again later");
        }

        return writing;
    }

    /// <summary>
    /// The folder of an owner's files.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <returns>The absolute folder.</returns>
    private string FolderOf(Guid? organization)
    {
        var root = StorageOptions.RootOf(storage.Value, environment);
        return organization is { } id ? StorageOptions.OrganizationFolder(root, id) : StorageOptions.PlatformFolder(root);
    }
}
