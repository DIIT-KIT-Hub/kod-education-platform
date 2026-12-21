using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Shared.Domain.Media;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the uploaded images (master database).
/// </summary>
internal sealed class MediaFileConfiguration : IEntityTypeConfiguration<MediaFile>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<MediaFile> builder)
    {
        builder.ToTable("media_files");
        builder.HasIndex(static m => m.NewsArticleId);
        builder.Property(static m => m.NewsArticleId).HasComment("The article (news_articles) using the image; no foreign key: the platform knows no module's table.");
        builder.HasIndex(static m => new { m.Purpose, m.CreatedAt });

        // NewsArticleId refers to an article of the Communication module, whose entities the platform does not know: no
        // foreign key. Deleting an article removes its images, and MediaCleanupService removes the ones never attached.
    }
}
