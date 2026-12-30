using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// The private files in an object storage (<see cref="FakeObjectStorage"/>): encrypted before they leave the server, written
/// again with a new key, packed into and brought back from a backup of either store, deleted with their organization, summed
/// up, copied from the folder and back.
/// </summary>
public sealed class ObjectStorageTests : IDisposable
{
    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The object storage.
    /// </summary>
    private readonly FakeObjectStorage _storage = new();

    /// <summary>
    /// The object storage as the cabinet opens it.
    /// </summary>
    private readonly S3BlobStore _objects;

    /// <summary>
    /// The folder as the cabinet opens it.
    /// </summary>
    private readonly FolderBlobStore _local;

    /// <summary>
    /// The services of the keys (an in-memory master database).
    /// </summary>
    private readonly ServiceProvider _services = new ServiceCollection()
        .AddDbContext<MasterDbContext>(static options => options.UseInMemoryDatabase($"objects-{Guid.NewGuid():N}"))
        .AddSingleton<IAuditLogger>(new RecordingAudit())
        .BuildServiceProvider();

    /// <summary>
    /// The keys of the files.
    /// </summary>
    private readonly FileKeys _keys;

    /// <summary>
    /// The organization.
    /// </summary>
    private readonly Organization _organization = new(Guid.CreateVersion7(), "FUND", "Фонд", "odc_org_fund");

    /// <summary>
    /// Initializes a new instance of the <see cref="ObjectStorageTests"/> class.
    /// </summary>
    public ObjectStorageTests()
    {
        _objects = _storage.Open(Path.Combine(_folder.Path, "spool"));
        _local = new FolderBlobStore(Path.Combine(_folder.Path, "files"));
        _keys = new FileKeys(
            _services.GetRequiredService<IServiceScopeFactory>(),
            new OrganizationSecrets(new EphemeralDataProtectionProvider()),
            Options.Create(new StorageOptions()),
            Options.Create(new OrganizationOptions()),
            _folder.Environment,
            TimeProvider.System);
        _organization.BeginCreation(null, null, _keys.NewFor(_organization.Id));
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets what the names of the organization's files begin with.
    /// </summary>
    private string Prefix => BlobNames.PrefixOf(_organization.Id);

    /// <summary>
    /// Gets the stores with the object storage in use.
    /// </summary>
    private BlobStores Stores => new(_local, _objects);

    /// <inheritdoc />
    public void Dispose()
    {
        _objects.Dispose();
        _storage.Dispose();
        _keys.Dispose();
        _services.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_saved_file_leaves_the_server_encrypted_and_reads_back()
    {
        var files = Files();
        byte[] content = [.. Enumerable.Repeat((byte)'x', 300_000)];

        var blob = await files.SaveAsync(new MemoryStream(content), "documents", 1_000_000, Token);

        var (name, stored) = Assert.Single(_storage.Objects);
        Assert.Equal($"odc/{Prefix}{blob.StorageKey}", name);
        Assert.Equal("ODC3"u8.ToArray(), stored[..4]);
        Assert.Equal(-1, stored.AsSpan().IndexOf(content.AsSpan(0, 64)));
        await using var read = await files.OpenReadAsync(blob.StorageKey, Token);
        Assert.Equal(SHA256.HashData(content), await SHA256.HashDataAsync(read, Token));
        Assert.Empty(_folder.Files());
    }

    [Fact]
    public async Task A_missing_or_changed_object_is_an_error()
    {
        var files = Files();
        var blob = await files.SaveAsync(new MemoryStream([1, 2, 3]), "documents", 10, Token);
        var name = Assert.Single(_storage.Objects).Key;
        var changed = _storage.Objects[name].ToArray();
        changed[^1] ^= 1;
        _storage.Objects[name] = changed;

        await Assert.ThrowsAnyAsync<CryptographicException>(async () =>
        {
            await using var read = await files.OpenReadAsync(blob.StorageKey, Token);
            await read.CopyToAsync(Stream.Null, Token);
        });

        _storage.Objects.Clear();
        await Assert.ThrowsAsync<FileNotFoundException>(() => files.OpenReadAsync(blob.StorageKey, Token));
    }

    [Fact]
    public async Task An_object_is_written_again_with_the_current_key_once()
    {
        var (old, current) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));
        var ring = new FileKeyRing(current, old);
        await StoreAsync(_objects, "documents/1", [1, 2, 3], old);

        Assert.True(await FileKeyRotation.RewriteObjectAsync(_objects, Prefix + "documents/1", "documents/1", ring, verify: true, Token));
        Assert.False(await FileKeyRotation.RewriteObjectAsync(_objects, Prefix + "documents/1", "documents/1", ring, verify: true, Token));

        Assert.Equal([1, 2, 3], await ReadAsync(_objects, "documents/1", new FileKeyRing(current)));
        Assert.Single(_storage.Objects);
        Assert.Empty(await FileKeyRotation.FindUnreadableObjectsAsync(_objects, Prefix, new FileKeyRing(current), Token));
        Assert.Single(await FileKeyRotation.FindUnreadableObjectsAsync(_objects, Prefix, new FileKeyRing(old), Token));
    }

    [Fact]
    public async Task A_file_deleted_while_it_is_written_again_does_not_come_back()
    {
        var (old, current) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));
        await StoreAsync(_objects, "documents/1", [1], old);
        var key = Assert.Single(_storage.Objects).Key;

        // The deletion comes right after the copy took the file's place: it takes the copy too.
        _storage.Then = request =>
        {
            if (request.Headers.Contains("x-amz-copy-source"))
            {
                _storage.Objects.TryRemove(key + BlobNames.RekeySuffix, out _);
            }
        };

        Assert.False(await FileKeyRotation.RewriteObjectAsync(_objects, Prefix + "documents/1", "documents/1", new FileKeyRing(current, old), verify: false, Token));
        Assert.Empty(_storage.Objects);
    }

    [Fact]
    public async Task A_backup_of_either_store_holds_the_same_and_restores_into_the_other()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        foreach (var store in new IBlobStore[] { _objects, _local })
        {
            await StoreAsync(store, "documents/2026/03/1", [1, 2, 3], key);

            // The files of the exports and imports done in the background live for days and are in no backup.
            await StoreAsync(store, "jobs/2026/03/2", [4, 5], key);
        }

        var name = Prefix + "documents/2026/03/1";
        await _objects.WriteAsync(name + BlobNames.RekeySuffix, replace: true, static (target, token) => target.WriteAsync(new byte[1], token).AsTask(), Token);
        var (fromObjects, fromFolder) = (Path.Combine(_folder.Path, "objects.zip"), Path.Combine(_folder.Path, "folder.zip"));

        await BackupFolder.PackObjectsAsync(_objects, Prefix, fromObjects, Token);
        await BackupFolder.PackAsync(_local.PathOf(Prefix), fromFolder, Token);

        Assert.Equal(["documents/2026/03/1"], await EntriesAsync(fromObjects));
        Assert.Equal(["documents/2026/03/1"], await EntriesAsync(fromFolder));

        var staged = Path.Combine(_folder.Path, "staged");
        await ZipFile.ExtractToDirectoryAsync(fromFolder, staged, Token);
        var restored = new RestoredObjects(_objects, _organization.Id);
        await restored.PlaceAsync(new ObjectRestoreMarker(Marker(), await restored.StageAsync(staged, Token), InPlace: false), Token);

        Assert.Equal([1, 2, 3], await ReadAsync(_objects, "documents/2026/03/1", new FileKeyRing(key)));
    }

    [Fact]
    public async Task A_replacement_cut_off_anywhere_is_finished_when_it_runs_again()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var staged = Directory.CreateDirectory(Path.Combine(_folder.Path, "staged", "documents")).FullName;
        for (var i = 0; i < 3; i++)
        {
            await File.WriteAllBytesAsync(Path.Combine(staged, $"new{i}"), [(byte)i], Token);
        }

        // How many requests that change something are let through before the storage is gone.
        for (var allowed = 0; allowed < 14; allowed++)
        {
            _storage.Refuse = static _ => false;
            _storage.Objects.Clear();
            await StoreAsync(_objects, "documents/old", [9], key);
            var restored = new RestoredObjects(_objects, _organization.Id);
            await restored.WriteAsync(new ObjectRestoreMarker(Marker(), await restored.StageAsync(Path.GetDirectoryName(staged)!, Token), InPlace: false), Token);
            var left = allowed;
            _storage.Refuse = request => request.Method != HttpMethod.Get && request.Method != HttpMethod.Head && Interlocked.Decrement(ref left) < 0;
            try
            {
                await restored.PlaceAsync((await restored.ReadAsync(Token))!, Token);
            }
            catch (StorageUnavailableException)
            {
                // Cut off here: the next run reads the marker again.
            }

            _storage.Refuse = static _ => false;
            await restored.PlaceAsync((await restored.ReadAsync(Token))!, Token);
            await restored.RemoveMarkerAsync(Token);

            Assert.Equal(
                [$"odc/{Prefix}documents/new0", $"odc/{Prefix}documents/new1", $"odc/{Prefix}documents/new2"],
                _storage.Objects.Keys.Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task Staged_files_that_are_missing_replace_nothing()
    {
        await StoreAsync(_objects, "documents/old", [9], RandomNumberGenerator.GetBytes(32));
        var restored = new RestoredObjects(_objects, _organization.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => restored.PlaceAsync(new ObjectRestoreMarker(Marker(), 1, InPlace: false), Token));

        Assert.Single(_storage.Objects);
    }

    [Fact]
    public async Task A_deleted_organization_leaves_nothing_and_touches_nobody_else()
    {
        await StoreAsync(_objects, "documents/1", [1], RandomNumberGenerator.GetBytes(32));
        var restored = new RestoredObjects(_objects, _organization.Id);
        await restored.WriteAsync(new ObjectRestoreMarker(Marker(), 0, InPlace: false), Token);
        _storage.Objects["odc/platform/tickets/1"] = [1];
        _storage.Objects[$"odc/{BlobNames.PrefixOf(Guid.NewGuid())}documents/1"] = [1];

        await restored.DeleteAllAsync(Token);
        await restored.DeleteAllAsync(Token);

        Assert.Equal(2, _storage.Objects.Count);
        Assert.DoesNotContain(_storage.Objects.Keys, name => name.Contains(BlobNames.RootOf(_organization.Id), StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_sum_of_an_organization_is_remembered_and_a_storage_that_is_down_gives_none()
    {
        await StoreAsync(_objects, "documents/1", [1], RandomNumberGenerator.GetBytes(32));
        var usage = new StorageUsage(Options.Create(new StorageOptions()), _folder.Environment, Stores);

        var (size, count) = await usage.OfAsync(_organization.Id, Token);
        _storage.Refuse = static _ => true;

        Assert.Equal(_storage.Objects.Values.Single().Length, size);
        Assert.Equal(1, count);
        Assert.Equal((size, count), await usage.OfAsync(_organization.Id, Token));
        Assert.Equal((0L, 0), await usage.OfAsync(Guid.NewGuid(), Token));
        Assert.False(await Stores.AnswersAsync(Token));
    }

    [Fact]
    public async Task Files_are_copied_there_and_back_and_only_what_is_missing_the_second_time()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        await StoreAsync(_local, "documents/1", [1, 2], key);
        await StoreAsync(_local, "documents/2", [3, 4], key);
        await _local.WriteAsync(BlobNames.RootOf(_organization.Id) + ".restore/documents/9", replace: true, static (target, token) => target.WriteAsync(new byte[1], token).AsTask(), Token);
        var copy = new StorageCopy(Stores);

        var first = await copy.CopyAsync(toObjects: true, verify: true, Token);
        await StoreAsync(_local, "documents/2", [3, 4], key);
        var second = await copy.CopyAsync(toObjects: true, verify: false, Token);

        Assert.Equal((2, 0, 2), (first.Copied, first.Present, first.Verified));
        Assert.Equal((1, 1), (second.Copied, second.Present));
        Assert.Empty(second.Failures);
        Assert.Equal([3, 4], await ReadAsync(_objects, "documents/2", new FileKeyRing(key)));

        await _local.DeleteAsync(Prefix + "documents/1", Token);
        Assert.Equal([Prefix + "documents/1"], (await copy.CopyAsync(toObjects: true, verify: false, Token)).Extra);
        Assert.Equal(1, (await copy.CopyAsync(toObjects: false, verify: true, Token)).Copied);
        Assert.Equal([1, 2], await ReadAsync(_local, "documents/1", new FileKeyRing(key)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_whole_files_of_a_category_are_listed_in_order_after_any_of_them_and_nothing_else(bool inObjects)
    {
        // Every page of the bucket holds one object, so the listing has to go on.
        _storage.PageSize = 1;
        var files = Files(new BlobStores(_local, inObjects ? _objects : null));
        var stored = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            stored.Add((await files.SaveAsync(new MemoryStream([1]), "signed", 10, Token)).StorageKey);
        }

        // Another category, a name that only begins alike, another organization and a copy not in its place yet.
        await files.SaveAsync(new MemoryStream([1]), "documents", 10, Token);
        await files.SaveAsync(new MemoryStream([1]), "signedx", 10, Token);
        IBlobStore store = inObjects ? _objects : _local;
        foreach (var name in new[] { BlobNames.PrefixOf(Guid.CreateVersion7()) + stored[0], Prefix + stored[0] + BlobNames.RekeySuffix })
        {
            await store.WriteAsync(name, replace: false, static (target, token) => target.WriteAsync(new byte[1], token).AsTask(), Token);
        }

        stored.Sort(StringComparer.Ordinal);
        var listed = await files.ListAsync("signed", null, Token).ToListAsync(Token);
        Assert.Equal(stored, listed.Select(static file => file.StorageKey));
        Assert.All(listed, static file => Assert.True(file.WrittenAt > DateTimeOffset.UnixEpoch));
        Assert.Equal(stored[1..], (await files.ListAsync("signed", stored[0], Token).ToListAsync(Token)).Select(static file => file.StorageKey));
        Assert.Empty(await files.ListAsync("signed", stored[^1], Token).ToListAsync(Token));
        Assert.Empty(await files.ListAsync("templates", null, Token).ToListAsync(Token));
        Assert.Throws<ArgumentException>(() => files.ListAsync("../signed", null, Token));
        Assert.Throws<ArgumentException>(() => files.ListAsync("signed", "signed/../documents", Token));
    }

    [Fact]
    public async Task Nothing_is_copied_while_a_restore_is_unfinished()
    {
        await new RestoredObjects(_objects, _organization.Id).WriteAsync(new ObjectRestoreMarker(Marker(), 0, InPlace: false), Token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new StorageCopy(Stores).CopyAsync(toObjects: true, verify: false, Token));
    }

    /// <summary>
    /// The names in an archive.
    /// </summary>
    /// <param name="path">The archive.</param>
    /// <returns>The names.</returns>
    private static async Task<List<string>> EntriesAsync(string path)
    {
        await using var archive = await ZipFile.OpenReadAsync(path, Token);
        return [.. archive.Entries.Select(static entry => entry.FullName)];
    }

    /// <summary>
    /// The marker of a restore of the organization.
    /// </summary>
    /// <returns>The marker.</returns>
    private RestoreMarker Marker() => new(_organization.Id, "backup", TimeProvider.System.GetUtcNow(), Guid.NewGuid(), null);

    /// <summary>
    /// Stores an encrypted file of the organization.
    /// </summary>
    /// <param name="store">Where.</param>
    /// <param name="key">Its storage key.</param>
    /// <param name="content">Its content.</param>
    /// <param name="secret">The key it is encrypted with.</param>
    /// <returns>A task.</returns>
    private Task StoreAsync(IBlobStore store, string key, byte[] content, byte[] secret)
        => store.WriteAsync(Prefix + key, replace: true, (target, token) => EncryptedFile.EncryptAsync(new MemoryStream(content), target, secret, key, token), Token);

    /// <summary>
    /// Reads a file of the organization.
    /// </summary>
    /// <param name="store">Where.</param>
    /// <param name="key">Its storage key.</param>
    /// <param name="ring">The keys that open it.</param>
    /// <returns>Its content.</returns>
    private async Task<byte[]> ReadAsync(IBlobStore store, string key, FileKeyRing ring)
    {
        await using var content = EncryptedFile.Read((await store.OpenReadAsync(Prefix + key, Token))!, ring, key);
        var copy = new MemoryStream();
        await content.CopyToAsync(copy, Token);
        return copy.ToArray();
    }

    /// <summary>
    /// The file storage of the organization.
    /// </summary>
    /// <param name="stores">Where the files are (the object storage by default).</param>
    /// <returns>The storage.</returns>
    private LocalFileStorage Files(BlobStores? stores = null)
    {
        var context = new OrganizationContext();
        context.Enter(_organization, OrganizationAccess.Member);
        return new(Options.Create(new StorageOptions()), _folder.Environment, TimeProvider.System, context, _keys, stores ?? Stores);
    }
}
