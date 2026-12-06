using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;

namespace ODC.Modules.Communication.News.Services;

/// <summary>
/// Removes the news of a deleted organization that live outside its database: its entries of the index of the news of
/// the whole cabinet and the images of its news (rows in the master database, files in the platform's storage).
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="media">The image storage.</param>
internal sealed class NewsRemoval(MasterDbContext master, IMediaStorage media) : IOrganizationRemoval
{
    /// <inheritdoc />
    public async Task RemoveAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await master.Set<GeneralArticle>().Where(a => a.OrganizationId == organizationId).ExecuteDeleteAsync(cancellationToken);

        // Rows first, then files: a file without a row is swept by the media cleanup, a row without a file would break.
        var images = master.MediaFiles.Where(m => m.OrganizationId == organizationId && m.Purpose == MediaPurpose.News);
        var imageIds = await images.Select(static m => m.Id).ToListAsync(cancellationToken);
        await images.ExecuteDeleteAsync(cancellationToken);
        imageIds.ForEach(media.Delete);
    }
}
