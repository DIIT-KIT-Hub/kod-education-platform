using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Communication.News.Dtos;

/// <summary>
/// Creates or updates a news article.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Summary">The lead.</param>
/// <param name="Body">The HTML body from the rich text editor (sanitized by the service).</param>
/// <param name="Category">The category.</param>
/// <param name="IsPinned">Whether the article is pinned.</param>
/// <param name="Publish">Whether the article is published.</param>
/// <param name="CoverImage">A new cover image, if any.</param>
/// <param name="RemoveCover">Whether to remove the existing cover.</param>
/// <param name="OrganizationId">The organization of the article; <see langword="null"/> for news of the whole cabinet.</param>
/// <param name="AllowComments">Whether readers may comment.</param>
public sealed record SaveNewsCommand(
    string Title,
    string Summary,
    string Body,
    NewsCategory Category,
    bool IsPinned,
    bool Publish,
    FileUpload? CoverImage,
    bool RemoveCover,
    Guid? OrganizationId,
    bool AllowComments = true);
