using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Media;

namespace ODC.Platform.UnitTests.Infrastructure.Media;

/// <summary>
/// The stored images without a row are found wherever they stand in the storage: every round goes on where the last one
/// stopped, and an image of which only the thumbnail is left is one too.
/// </summary>
/// <param name="database">The databases.</param>
public sealed class MediaSweepTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The services: the meters.
    /// </summary>
    private readonly ServiceProvider _services = new ServiceCollection()
        .AddMetrics()
        .BuildServiceProvider();

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        _services.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task Images_without_a_row_go_wherever_they_stand_and_the_others_stay()
    {
        database.Reset();
        var blobs = new FolderBlobStore(_folder.Path);
        using var keys = Keys();
        var storage = new LocalMediaStorage(Options.Create(new StorageOptions()), _folder.Environment, keys, new BlobStores(blobs, null));
        await using var db = new MasterDbContext(database.MasterOptions);

        // The first ones in the storage are kept, the last three have no row: one of them is only a thumbnail.
        var images = Enumerable.Range(1, 9).Select(static i => new Guid($"00000000-0000-0000-0000-0000000000{i:00}")).ToList();
        foreach (var id in images)
        {
            if (id != images[7])
            {
                await WriteAsync(blobs, id, string.Empty);
            }

            await WriteAsync(blobs, id, ".thumb");
        }

        db.AddRange(images.Take(6).Select(static id => new MediaFile(id, MediaPurpose.Avatar, Guid.CreateVersion7(), 1, 1, 1)));
        await db.SaveChangesAsync(Token);
        Assert.Equal(images, await storage.ListAsync(null, Token).Select(static image => image.Id).ToListAsync(Token));
        Assert.Equal(images.Skip(4), await storage.ListAsync(images[3], Token).Select(static image => image.Id).ToListAsync(Token));

        // They are young by the clock of the machine, then older than a month.
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var sweep = new OrphanSweep(new OdcMetrics(_services.GetRequiredService<IMeterFactory>()), clock, NullLogger<OrphanSweep>.Instance) { MaxExamined = 4 };
        Task<int> RoundAsync() => sweep.RunAsync(db, MediaCleanupService.ImagesOf(db, storage), "platform", Token);
        int[] young = [await RoundAsync(), await RoundAsync(), await RoundAsync()];
        Assert.All(young, static deleted => Assert.Equal(0, deleted));
        clock.Advance(OrphanSweep.Grace + TimeSpan.FromDays(1));

        Assert.Equal(0, await RoundAsync());
        Assert.Equal(2, await RoundAsync());
        Assert.Equal(1, await RoundAsync());

        Assert.Equal(images.Take(6), await storage.ListAsync(null, Token).Select(static image => image.Id).ToListAsync(Token));
        Assert.False(await db.Set<StorageSweepCursor>().AnyAsync(Token));
    }

    /// <summary>
    /// Writes a file of an image where the storage of images keeps it.
    /// </summary>
    /// <param name="blobs">The store.</param>
    /// <param name="id">The image.</param>
    /// <param name="suffix">The end of the name.</param>
    /// <returns>A task.</returns>
    private static Task WriteAsync(FolderBlobStore blobs, Guid id, string suffix)
        => blobs.WriteAsync(
            $"platform/media/{id.ToString("N")[^2..]}/{id:N}{suffix}",
            replace: false,
            static (target, token) => target.WriteAsync(new byte[1], token).AsTask(),
            Token);

    /// <summary>
    /// The keys of the files, never read: a sweep opens no image.
    /// </summary>
    /// <returns>The keys.</returns>
    private FileKeys Keys() => new(
        _services.GetRequiredService<IServiceScopeFactory>(),
        new OrganizationSecrets(new EphemeralDataProtectionProvider()),
        Options.Create(new StorageOptions()),
        Options.Create(new OrganizationOptions()),
        _folder.Environment,
        TimeProvider.System);
}
