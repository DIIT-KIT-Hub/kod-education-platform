using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Documents.Comments.Dtos;

/// <summary>
/// A page of a document's comments.
/// </summary>
/// <param name="Comments">The page, the newest first.</param>
/// <param name="CanWrite">Whether the current user may add a comment now (the document was sent and is not archived).</param>
public sealed record DocumentCommentsDto(PagedResult<DocumentCommentDto> Comments, bool CanWrite);
