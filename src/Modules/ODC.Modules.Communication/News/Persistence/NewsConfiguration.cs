using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Communication.News.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Communication.News.Persistence;

/// <summary>
/// Maps news articles with their comments, reactions and views (master database).
/// </summary>
internal sealed class NewsConfiguration :
    IEntityTypeConfiguration<NewsCategory>,
    IEntityTypeConfiguration<NewsArticle>,
    IEntityTypeConfiguration<NewsComment>,
    IEntityTypeConfiguration<NewsReaction>,
    IEntityTypeConfiguration<NewsView>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NewsCategory> builder)
    {
        // Reference data: the migration writes the rows, the cabinet never changes them.
        builder.ToTable("news_categories", static table =>
        {
            table.HasCheckConstraint("ck_news_categories_code", "code ~ '^[a-z][a-z-]*$'");
            table.HasCheckConstraint("ck_news_categories_name", "btrim(name) <> ''");
        });
        builder.Property(static c => c.Id).ValueGeneratedNever();
        builder.Property(static c => c.Code).HasMaxLength(NewsCategory.CodeMaxLength);
        builder.Property(static c => c.Name).HasMaxLength(NewsCategory.NameMaxLength).HasColumnType("citext");
        builder.HasIndex(static c => c.Code).IsUnique();
        builder.HasIndex(static c => c.Name).IsUnique();
        builder.HasData(NewsCategories.All);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NewsArticle> builder)
    {
        builder.ToTable("news_articles");

        // PostgreSQL "xmin": two editors saving one article at once cannot both win (409 concurrency).
        builder.Property<uint>("Version").IsRowVersion();
        builder.Property(static a => a.Slug).HasMaxLength(NewsArticle.SlugMaxLength);
        builder.Property(static a => a.Title).HasMaxLength(NewsArticle.TitleMaxLength).HasColumnType("citext");
        builder.Property(static a => a.Summary).HasMaxLength(NewsArticle.SummaryMaxLength).HasColumnType("citext");
        builder.Property(static a => a.Body).HasMaxLength(NewsArticle.BodyMaxLength);
        builder.Property(static a => a.CoverImageUrl).HasMaxLength(256);
        builder.Ignore(static a => a.IsPublished);
        builder.HasIndex(static a => a.Slug).IsUnique();
        builder.HasIndex(static a => new { a.IsPinned, a.PublishedAt });

        builder.HasOne(static a => a.Category)
            .WithMany()
            .HasForeignKey(static a => a.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static a => a.Author)
            .WithMany()
            .HasForeignKey(static a => a.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NewsComment> builder)
    {
        builder.ToTable("news_comments", static table => table.HasCheckConstraint(
            "ck_news_comments_depth",
            $"depth BETWEEN 0 AND {NewsComment.MaxDepth} AND (parent_id IS NULL) = (depth = 0)"));
        builder.Property(static c => c.Body).HasMaxLength(NewsComment.BodyMaxLength);
        builder.HasIndex(static c => new { c.ArticleId, c.ParentId, c.CreatedAt });

        // The replies of a thread in the order they were written, read in parts (audit RATE-05).
        builder.HasIndex(static c => new { c.ArticleId, c.RootId, c.CreatedAt, c.Id });

        builder.HasOne<NewsArticle>()
            .WithMany()
            .HasForeignKey(static c => c.ArticleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static c => c.Author)
            .WithMany()
            .HasForeignKey(static c => c.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<NewsComment>()
            .WithMany()
            .HasForeignKey(static c => c.ParentId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NewsReaction> builder)
    {
        builder.ToTable("news_reactions");

        // One reaction per reader and target: the article itself (no comment) or one of its comments. Two partial indexes
        // instead of one with NULLS NOT DISTINCT: each holds only its own rows.
        builder.HasIndex(static r => new { r.ArticleId, r.UserId })
            .IsUnique()
            .HasFilter("comment_id IS NULL")
            .HasDatabaseName("ix_news_reactions_article_reader");
        builder.HasIndex(static r => new { r.CommentId, r.UserId })
            .IsUnique()
            .HasFilter("comment_id IS NOT NULL")
            .HasDatabaseName("ix_news_reactions_comment_reader");
        builder.HasIndex(static r => r.ArticleId);

        builder.HasOne<NewsArticle>()
            .WithMany()
            .HasForeignKey(static r => r.ArticleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<NewsComment>()
            .WithMany()
            .HasForeignKey(static r => r.CommentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(static r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NewsView> builder)
    {
        builder.ToTable("news_views");
        builder.HasKey(static v => new { v.ArticleId, v.UserId });

        builder.HasOne<NewsArticle>()
            .WithMany()
            .HasForeignKey(static v => v.ArticleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(static v => v.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
