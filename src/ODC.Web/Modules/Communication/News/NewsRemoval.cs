using Microsoft.EntityFrameworkCore;
using ODC.Web.Infrastructure.Persistence;
using ODC.Web.Infrastructure.Tenancy;
using ODC.Web.Modules.Communication.News.Domain;
using ODC.Web.Shared.Domain.Media;
using ODC.Web.Shared.Media;

namespace ODC.Web.Modules.Communication.News;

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
