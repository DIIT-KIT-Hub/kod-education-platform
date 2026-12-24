using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Comments.Dtos;

/// <summary>
/// A comment to a document.
/// </summary>
/// <param name="Id">The comment.</param>
/// <param name="Author">The author.</param>
/// <param name="Position">The primary position of the author, if they hold one here.</param>
/// <param name="Body">The plain text; <see langword="null"/> once deleted.</param>
/// <param name="CreatedAt">When it was written.</param>
/// <param name="EditedAt">When its author changed it last.</param>
/// <param name="DeletedAt">When it was deleted.</param>
/// <param name="CanEdit">Whether the current user may change it.</param>
/// <param name="CanDelete">Whether the current user may delete it.</param>
public sealed record DocumentCommentDto(
    Guid Id,
    UserRefDto Author,
    string? Position,
    string? Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    DateTimeOffset? DeletedAt,
    bool CanEdit,
    bool CanDelete);
