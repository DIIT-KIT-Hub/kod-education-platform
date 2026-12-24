using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// The backups of the platform and of the organizations behind one face. Each takes its own locks.
/// </summary>
/// <param name="scopes">Creates the scope of each backup.</param>
/// <param name="platform">The platform's backups.</param>
/// <param name="organizations">The organizations' backups.</param>
internal sealed class BackupWork(IServiceScopeFactory scopes, PlatformBackups platform, OrganizationBackups organizations) : IBackupWork
{
    /// <inheritdoc />
    public async Task<BackupResult> MakeAsync(BackupTarget target, bool scheduled, CancellationToken cancellationToken)
    {
        if (target.OrganizationId is not { } id)
        {
            var written = await platform.BackupAsync(scheduled, cancellationToken);
            return new BackupResult(written.Folder, written.UnreadableFiles);
        }

        await using var scope = scopes.CreateAsyncScope();
        var folder = await scope.ServiceProvider.GetRequiredService<OrganizationProvisioning>().BackupAsync(id, scheduled, cancellationToken);
        return new BackupResult(folder, []);
    }

    /// <inheritdoc />
    public async Task VerifyAsync(BackupTarget target, string folder, CancellationToken cancellationToken)
    {
        if (target.OrganizationId is not { } id)
        {
            await platform.VerifyAsync(folder, cancellationToken);
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var organization = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Organizations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The organization is gone (deleted meanwhile).");
        await organizations.VerifyAsync(organization, folder, cancellationToken);
    }
}
