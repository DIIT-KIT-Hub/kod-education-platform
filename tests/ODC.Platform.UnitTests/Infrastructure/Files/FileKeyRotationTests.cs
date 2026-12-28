using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// The change of the key of an organization's files and of the platform's (audit finding DB-12) on PostgreSQL: every file
/// written again while it stays readable, the previous key kept until nothing needs it, a change cut off going on.
/// </summary>
/// <param name="database">The databases.</param>
public sealed class FileKeyRotationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The audit entries written.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The clock (it begins now: the temporary files of the test are young by it).
    /// </summary>
    private readonly FakeTimeProvider _clock = new(TimeProvider.System.GetUtcNow());

    /// <summary>
    /// The services of the test, once it asked for them.
    /// </summary>
    private ServiceProvider? _services;

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the change of the keys.
    /// </summary>
    private FileKeyRotation Rotation => Services.GetRequiredService<FileKeyRotation>();

    /// <summary>
    /// Gets the keys of the files.
    /// </summary>
    private FileKeys Keys => Services.GetRequiredService<FileKeys>();

    /// <summary>
    /// Gets the services: the master database, the keys and the change of them.
    /// </summary>
    private ServiceProvider Services => _services ??= Build();

    /// <inheritdoc />
    public void Dispose()
    {
        _services?.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task An_organizations_files_and_archives_read_with_the_new_key_and_the_old_one_goes_last()
    {
        var organization = await AddOrganizationAsync();
        var old = Keys.Of(organization);
        var content = RandomNumberGenerator.GetBytes(EncryptedFile.ChunkSize + 100);
        var saved = await Storage(organization).SaveAsync(new MemoryStream(content), "documents", content.Length, Token);
        var path = Path.Combine(FolderOf(organization), saved.StorageKey);
        var written = File.GetLastWriteTimeUtc(path).AddDays(-3);
        File.SetLastWriteTimeUtc(path, written);
        var archive = await WriteArchiveAsync($"fund-before-20260101-20260202-000000-{organization.Id:N}.jsonl.odc", old);
        var foreign = await WriteArchiveAsync("platform-before-20260101-20260202-000000.jsonl.odc", EncryptedFile.NewKey());
        var foreignBytes = await File.ReadAllBytesAsync(foreign, Token);

        var begun = await Rotation.BeginAsync(organization.Id, Token);

        Assert.Equal((false, 2), (begun.Completed, begun.Rewritten));
        Assert.Empty(begun.Failures);
        var changed = await ReadAsync(organization.Id);
        Assert.NotNull(changed.PreviousFileKey);
        Assert.NotEqual(old, Keys.Of(changed));

        // A server that still holds the registry of before reads the file written again: it asks for the keys anew.
        await using (var stale = await Storage(organization).OpenReadAsync(saved.StorageKey, Token))
        {
            Assert.Equal(content, await ReadAllAsync(stale));
        }

        _clock.Advance(FileKeyRotation.Settle);
        var finished = await Rotation.FinishAsync(organization.Id, Token);

        Assert.True(finished.Completed, string.Join("; ", finished.Failures));
        var current = await ReadAsync(organization.Id);
        Assert.Null(current.PreviousFileKey);
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        await using (var read = await Storage(current).OpenReadAsync(saved.StorageKey, Token))
        {
            Assert.Equal(content, await ReadAllAsync(read));
        }

        Assert.Throws<CryptographicException>(() => EncryptedFile.Read(File.OpenRead(path), old, saved.StorageKey));
        Assert.Equal(["{}"], await LinesAsync(archive, Keys.Of(current)));
        Assert.Equal(foreignBytes, await File.ReadAllBytesAsync(foreign, Token));
        Assert.Equal([AuditActions.FileKeyAdded, AuditActions.FileKeyRetired], _audit.Actions());
    }

    [Fact]
    public async Task The_platforms_files_and_images_get_its_new_key()
    {
        var organization = await AddOrganizationAsync();
        var ticket = await Storage(organization).SaveAsync(new MemoryStream([1, 2, 3]), "tickets", 10, Token);
        var media = new LocalMediaStorage(Options.Create(new StorageOptions()), _folder.Environment, Keys);
        var image = Guid.CreateVersion7();
        await media.SaveAsync(image, new ProcessedImage([4, 5], [6], 1, 1), Token);
        var old = await Keys.GetPlatformKeyAsync(Token);

        Assert.Equal(3, (await Rotation.BeginAsync(null, Token)).Rewritten);
        _clock.Advance(FileKeyRotation.Settle);
        Assert.True((await Rotation.FinishAsync(null, Token)).Completed);

        Assert.NotEqual(old, await Keys.GetPlatformKeyAsync(Token));
        Assert.Single((await Keys.GetPlatformRingAsync(Token)).Keys);
        await using var attachment = await Storage(organization).OpenReadAsync(ticket.StorageKey, Token);
        Assert.Equal([1, 2, 3], await ReadAllAsync(attachment));
        await using var thumbnail = await media.OpenReadAsync(image, thumbnail: true, Token);
        Assert.Equal([6], await ReadAllAsync(thumbnail!));
    }

    [Fact]
    public async Task A_file_that_does_not_read_keeps_the_previous_key_and_the_command_goes_on_later()
    {
        var organization = await AddOrganizationAsync();
        var saved = await Storage(organization).SaveAsync(new MemoryStream([1, 2, 3]), "documents", 10, Token);
        var path = Path.Combine(FolderOf(organization), saved.StorageKey);
        var whole = await File.ReadAllBytesAsync(path, Token);
        await File.WriteAllBytesAsync(path, whole[..^1], Token);

        var begun = await Rotation.BeginAsync(organization.Id, Token);
        Assert.Contains(Path.GetFullPath(path), Assert.Single(begun.Failures), StringComparison.Ordinal);
        _clock.Advance(FileKeyRotation.Settle);
        Assert.False((await Rotation.FinishAsync(organization.Id, Token)).Completed);
        var kept = await ReadAsync(organization.Id);
        Assert.NotNull(kept.PreviousFileKey);

        // Repaired from a backup, the file still has the previous key; the same change goes on, no third key appears.
        await File.WriteAllBytesAsync(path, whole, Token);
        Assert.Equal(1, (await Rotation.BeginAsync(organization.Id, Token)).Rewritten);
        Assert.Equal(kept.FileKey, (await ReadAsync(organization.Id)).FileKey);
        Assert.True((await Rotation.FinishAsync(organization.Id, Token)).Completed);
        Assert.Equal([AuditActions.FileKeyAdded, AuditActions.FileKeyRetired], _audit.Actions());
    }

    [Fact]
    public async Task Files_no_key_opens_are_found_and_those_of_both_keys_are_not()
    {
        var organization = await AddOrganizationAsync();
        var old = await Storage(organization).SaveAsync(new MemoryStream([1]), "documents", 10, Token);
        await Rotation.BeginAsync(organization.Id, Token);
        var changed = await ReadAsync(organization.Id);
        await Storage(changed).SaveAsync(new MemoryStream([2]), "documents", 10, Token);
        var folder = FolderOf(organization);
        var ring = Keys.RingOf(changed);
        Assert.Empty(await FileKeyRotation.FindUnreadableAsync(folder, ring, Token));

        // One of a key nobody has, one that is no encrypted file, and one still being written, which is none yet.
        var foreign = Path.Combine(folder, "documents", "foreign");
        await using (var target = File.Create(foreign))
        {
            await EncryptedFile.EncryptAsync(new MemoryStream([3]), target, EncryptedFile.NewKey(), "documents/foreign", Token);
        }

        var plain = Path.Combine(folder, "documents", "plain");
        await File.WriteAllTextAsync(plain, "plain", Token);
        await File.WriteAllTextAsync(Path.Combine(folder, "documents", "upload.tmp"), "half", Token);

        Assert.Equal([foreign, plain], (await FileKeyRotation.FindUnreadableAsync(folder, ring, Token)).Order(StringComparer.Ordinal));
        Assert.True(File.Exists(Path.Combine(folder, old.StorageKey)));
        Assert.Empty(await FileKeyRotation.FindUnreadableAsync(Path.Combine(folder, "none"), ring, Token));
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_named_with_the_reason_and_not_as_one_without_a_key()
    {
        // Review R5-D07: a failure of the disk or of the permissions was called a file no key opens.
        var organization = await AddOrganizationAsync();
        var saved = await Storage(organization).SaveAsync(new MemoryStream([1]), "documents", 10, Token);
        var folder = FolderOf(organization);
        var path = Path.GetFullPath(Path.Combine(folder, saved.StorageKey));
        await using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var named = Assert.Single(await FileKeyRotation.FindUnreadableAsync(folder, Keys.RingOf(organization), Token));

            Assert.Contains("(could not be read: ", named, StringComparison.Ordinal);
            Assert.StartsWith(path, Path.GetFullPath(named[..named.IndexOf(" (could not", StringComparison.Ordinal)]), StringComparison.Ordinal);
        }

        Assert.Empty(await FileKeyRotation.FindUnreadableAsync(folder, Keys.RingOf(organization), Token));
    }

    [Fact]
    public async Task A_file_still_being_written_with_the_previous_key_keeps_it()
    {
        var organization = await AddOrganizationAsync();
        var old = Keys.Of(organization);
        await Rotation.BeginAsync(organization.Id, Token);
        _clock.Advance(FileKeyRotation.Settle);
        var writing = Path.Combine(Directory.CreateDirectory(Path.Combine(FolderOf(organization), "documents")).FullName, "upload.tmp");
        await using (var target = File.Create(writing))
        {
            await EncryptedFile.EncryptAsync(new MemoryStream([1]), target, old, "documents/upload", Token);
        }

        var refused = await Rotation.FinishAsync(organization.Id, Token);
        Assert.False(refused.Completed);
        Assert.Contains("still being written", Assert.Single(refused.Failures), StringComparison.Ordinal);

        File.Delete(writing);
        Assert.True((await Rotation.FinishAsync(organization.Id, Token)).Completed);
    }

    [Fact]
    public async Task A_deleted_file_takes_its_copy_with_the_new_key_along()
    {
        var organization = await AddOrganizationAsync();
        var storage = Storage(organization);
        var saved = await storage.SaveAsync(new MemoryStream([1]), "documents", 10, Token);
        await File.WriteAllBytesAsync(Path.Combine(FolderOf(organization), saved.StorageKey + ".rekey.tmp"), [1], Token);

        await storage.DeleteAsync(saved.StorageKey, Token);

        Assert.Empty(_folder.Files());
    }

    /// <summary>
    /// Reads a stream to its end.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <returns>Its content.</returns>
    private static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Token);
        return copy.ToArray();
    }

    /// <summary>
    /// Reads the lines of an archive.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="key">Its key.</param>
    /// <returns>The lines.</returns>
    private static async Task<List<string>> LinesAsync(string file, byte[] key)
    {
        List<string> lines = [];
        await foreach (var line in AuditArchives.ReadAsync(file, key, Token))
        {
            lines.Add(line);
        }

        return lines;
    }

    /// <summary>
    /// Builds the services on the emptied database.
    /// </summary>
    /// <returns>The services.</returns>
    private ServiceProvider Build()
    {
        database.Reset();
        string connection;
        using (var master = new MasterDbContext(database.MasterOptions))
        {
            connection = master.Database.GetConnectionString()!;
        }

        var services = new ServiceCollection()
            .AddDbContext<MasterDbContext>(options => database.UseMaster(options))
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton<IHostEnvironment>(_folder.Environment)
            .AddSingleton(Options.Create(new StorageOptions()))
            .AddSingleton(Options.Create(new OrganizationOptions { SeparateRoles = false }))
            .AddSingleton(Options.Create(new DatabaseOptions()))
            .AddSingleton(new OrganizationSecrets(new EphemeralDataProtectionProvider()))
            .AddSingleton(new MasterDatabase(connection, new DatabaseOptions { SeparateRole = false }))
            .AddSingleton(provider => new OrganizationDatabases(connection, provider.GetRequiredService<OrganizationSecrets>(), provider.GetRequiredService<IOptions<OrganizationOptions>>()))
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton<OrganizationDatabaseAdmin>()
            .AddSingleton<OrganizationRegistry>()
            .AddSingleton<FileKeys>()
            .AddSingleton(new AuditAnchors(Path.Combine(_folder.Path, "chain")))
            .AddSingleton<AuditChainKeys>()
            .AddSingleton<PostgresTools>()
            .AddSingleton<RestoredTrails>()
            .AddSingleton<OrganizationBackups>()
            .AddSingleton(provider => new AuditArchives(
                provider.GetRequiredService<OrganizationDatabases>(),
                provider.GetRequiredService<MasterDatabase>(),
                provider.GetRequiredService<FileKeys>(),
                provider.GetRequiredService<IServiceScopeFactory>(),
                provider.GetRequiredService<IOptions<OrganizationOptions>>(),
                _folder.Environment,
                _clock))
            .AddSingleton<FileKeyRotation>();
        _audit.Register(services);
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Registers an active organization with a key of its files.
    /// </summary>
    /// <returns>The organization as a unit of work holds it.</returns>
    private async Task<Organization> AddOrganizationAsync()
    {
        var organization = new Organization(Guid.CreateVersion7(), "FUND", "Фонд", "odc_org_fund");
        organization.BeginCreation(null, null, Keys.NewFor(organization.Id));
        organization.Activate();
        await using var scope = Services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        master.Organizations.Add(organization);
        await master.SaveChangesAsync(Token);

        // The platform's key comes with the start; its entry is no part of a test here.
        await Keys.GetPlatformKeyAsync(Token);
        _audit.Entries.Clear();
        return await ReadAsync(organization.Id);
    }

    /// <summary>
    /// Reads an organization as the registry holds it now.
    /// </summary>
    /// <param name="id">Its identifier.</param>
    /// <returns>The organization.</returns>
    private async Task<Organization> ReadAsync(Guid id)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Organizations.AsNoTracking().SingleAsync(o => o.Id == id, Token);
    }

    /// <summary>
    /// The file storage of an organization.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The storage.</returns>
    private LocalFileStorage Storage(Organization organization)
    {
        var context = new OrganizationContext();
        context.Enter(organization, OrganizationAccess.Member);
        return new(Options.Create(new StorageOptions()), _folder.Environment, _clock, context, Keys);
    }

    /// <summary>
    /// The folder of an organization's files.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The folder.</returns>
    private string FolderOf(Organization organization)
        => StorageOptions.OrganizationFolder(StorageOptions.RootOf(new StorageOptions(), _folder.Environment), organization.Id);

    /// <summary>
    /// Writes an audit archive of one entry.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="key">Its key.</param>
    /// <returns>Its path.</returns>
    private async Task<string> WriteArchiveAsync(string name, byte[] key)
    {
        var folder = AuditArchives.FolderOf(new OrganizationOptions(), _folder.Environment);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        await using var target = File.Create(file);
        await EncryptedFile.EncryptAsync(new MemoryStream("{}\n"u8.ToArray()), target, key, AuditArchives.Binding, Token);
        return file;
    }
}
