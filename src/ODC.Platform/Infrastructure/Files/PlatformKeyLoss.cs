using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The way out of <see cref="PlatformKeyMissingException"/> when the key of the platform's files is lost for good (review
/// R5-Y01; operator command <c>platform-key lost [--yes]</c>). Without the key nothing it encrypted can be read again, so
/// the start refuses to create a new one while traces of it remain; this lists them and, confirmed, takes them out of the
/// way: the platform's folder of the private storage (the attachments of requests to the support, every image) is renamed
/// to <c>platform-lost-&lt;moment&gt;</c> and the platform's archives of the audit trail are moved into
/// <c>&lt;archives&gt;/lost-&lt;moment&gt;/</c> — nothing is deleted, should the key turn up —, the rows that name those files
/// are forgotten in one save of the master database with the audit entry <see cref="AuditActions.PlatformKeyLost"/> (the
/// profile photos taken off the accounts, so their people are asked for a new one; the rows of the images; every
/// module's rows through <see cref="IPlatformFileReferences.ForgetAsync"/>), and then the new key is created and audited
/// (<see cref="AuditActions.PlatformKeyCreated"/>). Run again after a crash, it goes on where it stopped: what was moved
/// is gone from the places it looks, and what was saved is no trace any more.
/// </summary>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="keys">The keys of the files.</param>
/// <param name="storage">The storage settings (the platform's folder).</param>
/// <param name="organizations">The settings of organizations (the folder of the audit archives).</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="stores">Where the files are (null: the private folder); in an object storage they are moved one by one, and
/// what a cut left under the former names is moved by the next run.</param>
public sealed class PlatformKeyLoss(
    IServiceScopeFactory scopes,
    FileKeys keys,
    IOptions<StorageOptions> storage,
    IOptions<OrganizationOptions> organizations,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    BlobStores? stores = null)
{
    /// <summary>
    /// What shows the lost key existed (<see cref="PlatformKeyMissingException.Traces"/>).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the master database still holds the key, and the traces (empty: none).</returns>
    public async Task<(bool KeyExists, IReadOnlyList<string> Traces)> DescribeAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        if (await KeyExistsAsync(master, cancellationToken))
        {
            return (true, []);
        }

        return (false, await keys.FindTracesAsync(scope.ServiceProvider, master, cancellationToken));
    }

    /// <summary>
    /// Takes the traces of the lost key out of the way and creates a new key (the class's description). Every server
    /// must be stopped and the caller holds the start's lock, so no start creates a key or writes a file meanwhile.
    /// The lock is confirmed before anything is moved and again before the rows are forgotten (review R5-Z02).
    /// </summary>
    /// <param name="held">The start's lock the caller holds (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="InvalidOperationException">When the master database holds the key: nothing is lost.</exception>
    public async Task<PlatformKeyLossReport> DeclareLostAsync(MasterLock? held, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        if (await KeyExistsAsync(master, cancellationToken))
        {
            throw new InvalidOperationException("The master database holds the key of the platform's files: nothing is lost, and nothing was changed.");
        }

        var moment = timeProvider.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

        // The files first, renamed and never deleted: should the key turn up, they are put back by hand.
        var root = StorageOptions.RootOf(storage.Value, environment);
        var platformFolder = StorageOptions.PlatformFolder(root);
        string? filesAside = null;
        if (held is not null)
        {
            await held.EnsureHeldAsync(cancellationToken);
        }

        if (Directory.Exists(platformFolder))
        {
            filesAside = Path.Combine(root, "platform-lost-" + moment);
            DurableMoves.MoveFolder(platformFolder, filesAside);
        }

        if (stores?.Objects is { } objects && await objects.HoldsAsync(BlobNames.Platform, cancellationToken))
        {
            var lost = $"platform-lost-{moment}/";
            await objects.MoveAllAsync(BlobNames.Platform, lost, cancellationToken);
            filesAside = objects.AddressOf(lost);
        }

        var archivesFolder = AuditArchives.FolderOf(organizations.Value, environment);
        var archives = await FileKeys.PlatformArchivesAsync(master, archivesFolder, cancellationToken);
        string? archivesAside = null;
        if (archives.Count > 0)
        {
            archivesAside = Path.Combine(archivesFolder, "lost-" + moment);
            DurableMoves.CreatePrivateFolder(archivesAside);
            foreach (var archive in archives)
            {
                DurableMoves.MoveFile(archive, Path.Combine(archivesAside, Path.GetFileName(archive)));
            }
        }

        if (held is not null)
        {
            await held.EnsureHeldAsync(cancellationToken);
        }

        // The rows that name those files, forgotten in one save with the audit entry. A photo is taken off its account
        // (MemberSync copies the change into the organizations), so the person is asked for a new one.
        var withPhotos = await master.Users.Where(static u => u.PhotoId != null).ToListAsync(cancellationToken);
        foreach (var user in withPhotos)
        {
            user.RemovePhoto();
        }

        var images = await master.MediaFiles.ToListAsync(cancellationToken);
        master.MediaFiles.RemoveRange(images);
        var references = 0;
        foreach (var module in scope.ServiceProvider.GetServices<IPlatformFileReferences>())
        {
            references += await module.ForgetAsync(cancellationToken);
        }

        var report = new PlatformKeyLossReport(filesAside, archivesAside, archives.Count, withPhotos.Count, images.Count, references);
        scope.ServiceProvider.GetRequiredService<IAuditLogger>().Add(
            AuditActions.PlatformKeyLost,
            nameof(PlatformSecret),
            PlatformSecret.FileKeysName,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Оператор визнав ключ файлів платформи втраченим: теку файлів платформи відкладено ({filesAside ?? "її не було"}), архівів журналу аудиту відкладено {archives.Count} ({archivesAside ?? "—"}); забуто фото профілю {withPhotos.Count}, зображень {images.Count}, вкладень звернень та інших записів модулів {references}. Далі створюється новий ключ"),
            AuditTrail.Platform);
        await master.SaveChangesAsync(cancellationToken);

        // Nothing shows the old key any more: the new one is created (and audited) as on a first start.
        await keys.GetPlatformKeyAsync(cancellationToken);
        return report;
    }

    /// <summary>
    /// Whether the master database holds the key of the platform's files.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private static Task<bool> KeyExistsAsync(MasterDbContext master, CancellationToken cancellationToken)
        => master.PlatformSecrets.AsNoTracking().AnyAsync(static s => s.Name == PlatformSecret.FileKeysName, cancellationToken);
}
