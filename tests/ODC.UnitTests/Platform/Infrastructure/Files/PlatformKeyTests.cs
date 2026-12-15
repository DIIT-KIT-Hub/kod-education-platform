using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.UnitTests.Platform.Infrastructure.Files;

/// <summary>
/// The key of the platform's files (review R5-V07): created — and audited in the platform's trail — only when nothing shows
/// that one existed; a master database without it while files, archives or rows encrypted with one exist stops with the
/// explanation instead of a new key that would leave them unreadable.
/// </summary>
public sealed class PlatformKeyTests : IDisposable
{
    /// <summary>
    /// The content root of the test (the private storage and the backup folder under it).
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The audit entries written.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The Data Protection of the keys (one for the whole test, so a second instance reads what the first wrote).
    /// </summary>
    private readonly OrganizationSecrets _secrets = new(new EphemeralDataProtectionProvider());

    /// <summary>
    /// The services: an in-memory master database, the audit and the modules' references to platform files.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The description a module's reference gives, or <see langword="null"/> for none.
    /// </summary>
    private string? _reference;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformKeyTests"/> class.
    /// </summary>
    public PlatformKeyTests()
    {
        // One name for the whole test: the options are built again for every scope.
        var database = $"platform-key-{Guid.NewGuid():N}";
        var services = new ServiceCollection()
            .AddDbContext<MasterDbContext>(options => options.UseInMemoryDatabase(database))
            .AddSingleton<IPlatformFileReferences>(new References(this));
        _audit.Register(services);
        _services = services.BuildServiceProvider();
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the folder of the platform's private files.
    /// </summary>
    private string PlatformFolder => StorageOptions.PlatformFolder(StorageOptions.RootOf(new StorageOptions(), _folder.Environment));

    /// <summary>
    /// Gets the folder of the audit archives.
    /// </summary>
    private string ArchiveFolder => AuditArchives.FolderOf(new OrganizationOptions(), _folder.Environment);

    /// <inheritdoc />
    public void Dispose()
    {
        _services.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task Without_any_trace_the_key_is_created_once_and_audited_in_the_platforms_trail()
    {
        // An empty storage folder and temporary files of an interrupted write show nothing.
        Directory.CreateDirectory(PlatformFolder);
        await File.WriteAllTextAsync(Path.Combine(PlatformFolder, "upload.tmp"), "partial", Token);

        using var keys = Keys();
        var key = await keys.GetPlatformKeyAsync(Token);

        Assert.Equal(32, key.Length);
        Assert.Equal([AuditActions.PlatformKeyCreated], _audit.Actions());

        // Another server (another instance) reads the stored key and creates nothing.
        using var other = Keys();
        Assert.Equal(key, await other.GetPlatformKeyAsync(Token));
        Assert.Single(_audit.Entries);

        // Once stored, files encrypted with it are what they should be: no refusal.
        await File.WriteAllTextAsync(Path.Combine(PlatformFolder, "file.bin"), "encrypted", Token);
        using var third = Keys();
        Assert.Equal(key, await third.GetPlatformKeyAsync(Token));
    }

    [Fact]
    public async Task A_file_of_the_platforms_storage_without_the_key_stops_with_the_explanation()
    {
        Directory.CreateDirectory(Path.Combine(PlatformFolder, "tickets", "2026"));
        await File.WriteAllTextAsync(Path.Combine(PlatformFolder, "tickets", "2026", "attachment.bin"), "encrypted", Token);

        await AssertRefusedAsync("the platform's files");
    }

    [Fact]
    public async Task An_archive_of_a_deleted_organization_or_of_the_platform_without_the_key_stops_with_the_explanation()
    {
        Directory.CreateDirectory(ArchiveFolder);
        await File.WriteAllTextAsync(Path.Combine(ArchiveFolder, $"fund-deleted-{Guid.NewGuid():N}.jsonl.odc"), "encrypted", Token);
        await AssertRefusedAsync("the audit archives");

        File.Delete(Directory.EnumerateFiles(ArchiveFolder).Single());
        await File.WriteAllTextAsync(Path.Combine(ArchiveFolder, "platform-before-20260101-20261201-120000.jsonl.odc"), "encrypted", Token);
        await AssertRefusedAsync("the audit archives");
    }

    [Fact]
    public async Task An_operators_archive_of_an_organization_the_registry_holds_is_its_own_while_one_of_an_unknown_organization_is_the_platforms()
    {
        // The registry holds the organization: its archive is encrypted with its own key, nothing of the platform.
        var organization = new Organization(Guid.CreateVersion7(), "ORG", "ORG", "odc_org_org");
        using (var keys = Keys())
        {
            organization.BeginCreation(null, null, keys.NewFor(organization.Id));
        }

        await using (var scope = _services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.Organizations.Add(organization);
            await master.SaveChangesAsync(Token);
        }

        Directory.CreateDirectory(ArchiveFolder);
        await File.WriteAllTextAsync(Path.Combine(ArchiveFolder, $"org-before-20260101-20261201-120000-{organization.Id:N}.jsonl.odc"), "encrypted", Token);
        using (var keys = Keys())
        {
            await keys.GetPlatformKeyAsync(Token);
        }

        // Without the key, one of an organization the registry no longer holds was given to the platform at its deletion.
        await using (var scope = _services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.PlatformSecrets.RemoveRange(master.PlatformSecrets);
            await master.SaveChangesAsync(Token);
        }

        await File.WriteAllTextAsync(Path.Combine(ArchiveFolder, $"gone-before-20260101-20261201-120000-{Guid.NewGuid():N}.jsonl.odc"), "encrypted", Token);
        await AssertRefusedAsync("the audit archives");
    }

    [Fact]
    public async Task Images_or_a_modules_rows_of_platform_files_without_the_key_stop_with_the_explanation()
    {
        await using (var scope = _services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.MediaFiles.Add(new MediaFile(Guid.CreateVersion7(), MediaPurpose.Avatar, Guid.CreateVersion7(), 100, 320, 320));
            await master.SaveChangesAsync(Token);
        }

        await AssertRefusedAsync("images in the master database");

        await using (var scope = _services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.MediaFiles.RemoveRange(master.MediaFiles);
            await master.SaveChangesAsync(Token);
        }

        _reference = "attachments of requests to the support (ticket_attachments)";
        await AssertRefusedAsync("ticket_attachments");
    }

    [Fact]
    public async Task A_key_declared_lost_moves_its_files_and_archives_aside_forgets_their_rows_and_a_new_key_follows()
    {
        // Review R5-Y01: PlatformKeyMissingException had no way out short of moving files by hand and editing tables.
        Directory.CreateDirectory(Path.Combine(PlatformFolder, "media"));
        await File.WriteAllTextAsync(Path.Combine(PlatformFolder, "media", "photo.avif"), "encrypted", Token);
        Directory.CreateDirectory(ArchiveFolder);
        var deleted = Path.Combine(ArchiveFolder, $"fund-deleted-{Guid.NewGuid():N}.jsonl.odc");
        await File.WriteAllTextAsync(deleted, "encrypted", Token);
        var photo = new MediaFile(Guid.CreateVersion7(), MediaPurpose.Avatar, Guid.CreateVersion7(), 100, 320, 320);
        var user = new ODC.Platform.Shared.Domain.Users.User("person@odc.local", "Особа", "Тестова", null);
        user.SetPhoto(photo.Id);
        await using (var scope = _services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.MediaFiles.Add(photo);
            master.Users.Add(user);
            await master.SaveChangesAsync(Token);
        }

        _reference = "attachments of requests to the support (ticket_attachments)";
        using var keys = Keys();
        var loss = new PlatformKeyLoss(_services.GetRequiredService<IServiceScopeFactory>(), keys, Options.Create(new StorageOptions()), Options.Create(new OrganizationOptions()), _folder.Environment, _clock);

        // Listed first: the traces, nothing changed.
        var (exists, traces) = await loss.DescribeAsync(Token);
        Assert.False(exists);
        Assert.Equal(4, traces.Count);
        Assert.True(File.Exists(deleted));

        var report = await loss.DeclareLostAsync(null, Token);

        // Moved aside, never deleted; the rows forgotten; the loss audited before the new key.
        Assert.False(Directory.Exists(PlatformFolder));
        Assert.True(File.Exists(Path.Combine(report.FilesAside!, "media", "photo.avif")));
        Assert.EndsWith("platform-lost-20261213T100000Z", report.FilesAside, StringComparison.Ordinal);
        Assert.False(File.Exists(deleted));
        Assert.True(File.Exists(Path.Combine(report.ArchivesAside!, Path.GetFileName(deleted))));
        Assert.Equal((1, 1, 1, 2), (report.Archives, report.Photos, report.Images, report.References));
        Assert.Equal([AuditActions.PlatformKeyLost, AuditActions.PlatformKeyCreated], _audit.Actions());
        await using (var scope = _services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            Assert.Null((await master.Users.SingleAsync(Token)).PhotoId);
            Assert.False(await master.MediaFiles.AnyAsync(Token));
            Assert.True(await master.PlatformSecrets.AnyAsync(Token));
        }

        // With the new key in place, the command changes nothing more.
        Assert.True((await loss.DescribeAsync(Token)).KeyExists);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loss.DeclareLostAsync(null, Token));
        Assert.Equal(2, _audit.Entries.Count);
    }

    /// <summary>
    /// Asserts that the key is refused with the explanation naming a trace, nothing created and nothing audited.
    /// </summary>
    /// <param name="trace">A part of the trace's description.</param>
    /// <returns>A task.</returns>
    private async Task AssertRefusedAsync(string trace)
    {
        var audited = _audit.Entries.Count;
        using var keys = Keys();
        var refused = await Assert.ThrowsAsync<PlatformKeyMissingException>(() => keys.GetPlatformKeyAsync(Token));
        Assert.Contains(refused.Traces, t => t.Contains(trace, StringComparison.Ordinal));
        Assert.Contains("DEPLOYMENT.md", refused.Message, StringComparison.Ordinal);
        Assert.Contains("platform-key lost", refused.Message, StringComparison.Ordinal);
        Assert.Equal(audited, _audit.Entries.Count);

        await using var scope = _services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<MasterDbContext>().PlatformSecrets.AnyAsync(Token));
    }

    /// <summary>
    /// The keys of the files over the test's services and folder.
    /// </summary>
    /// <returns>The keys.</returns>
    private FileKeys Keys() => new(
        _services.GetRequiredService<IServiceScopeFactory>(),
        _secrets,
        Options.Create(new StorageOptions()),
        Options.Create(new OrganizationOptions()),
        _folder.Environment,
        _clock);

    /// <summary>
    /// A module's rows of platform files, as the test sets them.
    /// </summary>
    /// <param name="test">The test.</param>
    private sealed class References(PlatformKeyTests test) : IPlatformFileReferences
    {
        /// <inheritdoc />
        public Task<string?> DescribeAsync(CancellationToken cancellationToken) => Task.FromResult(test._reference);

        /// <inheritdoc />
        public Task<int> ForgetAsync(CancellationToken cancellationToken)
        {
            var forgotten = test._reference is null ? 0 : 2;
            test._reference = null;
            return Task.FromResult(forgotten);
        }
    }
}
