using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Communication.News.Discussion.Services;

/// <summary>
/// A comment projected from the database.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="ParentId">The parent comment.</param>
/// <param name="RootId">The top-level comment of its thread.</param>
/// <param name="Depth">The nesting level.</param>
/// <param name="AuthorId">The author.</param>
/// <param name="LastName">The author's last name.</param>
/// <param name="FirstName">The author's first name.</param>
/// <param name="MiddleName">The author's patronymic.</param>
/// <param name="PhotoId">The author's photo.</param>
/// <param name="Body">The text.</param>
/// <param name="CreatedAt">The moment of writing.</param>
/// <param name="EditedAt">The moment of the last edit.</param>
/// <param name="IsDeleted">Whether the comment was deleted.</param>
internal sealed record NewsCommentRow(
    Guid Id,
    Guid? ParentId,
    Guid RootId,
    int Depth,
    Guid AuthorId,
    string LastName,
    string FirstName,
    string? MiddleName,
    Guid? PhotoId,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    bool IsDeleted)
{
    /// <summary>
    /// Gets the author as shown to people.
    /// </summary>
    public UserRefDto Author => new(AuthorId, MiddleName is null ? $"{LastName} {FirstName}" : $"{LastName} {FirstName} {MiddleName}", PhotoId);
}
