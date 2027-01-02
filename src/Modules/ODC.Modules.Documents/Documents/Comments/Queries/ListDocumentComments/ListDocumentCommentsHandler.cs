using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Comments.Dtos;
using ODC.Modules.Documents.Documents.Comments.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Queries.ListDocumentComments;

/// <summary>
/// Reads the page with what the current user may do with each comment.
/// </summary>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">How much of the document the user reads.</param>
/// <param name="comments">The rules of the comments.</param>
/// <param name="desk">Who manages the document.</param>
internal sealed class ListDocumentCommentsHandler(PositionDirectory directory, ICurrentUser currentUser, DocumentAccess access, DocumentCommentDesk comments, DocumentService desk)
    : IRequestHandler<ListDocumentCommentsQuery, Result<DocumentCommentsDto>>
{
    /// <summary>
    /// How many comments a page has.
    /// </summary>
    public const int PageSize = 10;

    /// <inheritdoc />
    public async Task<Result<DocumentCommentsDto>> HandleAsync(ListDocumentCommentsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await access.FindAsync(request.DocumentId, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        var page = await comments.Of(reading)
            .AsNoTracking()
            .OrderByDescending(static c => c.CreatedAt)
            .ThenByDescending(static c => c.Id)
            .ToPagedResultAsync(
                static rows => rows.Select(static c => new
                {
                    c.Id,
                    c.AuthorId,
                    AuthorName = c.Author!.LastName + " " + c.Author.FirstName + (c.Author.MiddleName != null ? " " + c.Author.MiddleName : string.Empty),
                    c.Author.PhotoId,
                    c.Body,
                    c.CreatedAt,
                    c.EditedAt,
                    c.DeletedAt,
                }),
                new PageRequest { Page = request.Page, PageSize = PageSize },
                cancellationToken);

        var positions = await directory.GetPrimaryAsync(page.Items.Select(static c => c.AuthorId), cancellationToken);
        var isOpen = DocumentCommentDesk.IsOpen(reading.Document);
        var manages = isOpen && await desk.MayManageAsync(reading.Document, cancellationToken);
        var items = page.Items.Select(c =>
        {
            var changeable = isOpen && c.DeletedAt is null;
            var own = c.AuthorId == currentUser.Id;
            return new DocumentCommentDto(
                c.Id,
                new UserRefDto(c.AuthorId, c.AuthorName, c.PhotoId),
                positions.GetValueOrDefault(c.AuthorId)?.InUnit,
                c.DeletedAt is null ? c.Body : null,
                c.CreatedAt,
                c.EditedAt,
                c.DeletedAt,
                CanEdit: changeable && own,
                CanDelete: changeable && (own || manages));
        });
        return new DocumentCommentsDto(new PagedResult<DocumentCommentDto>([.. items], page.Page, page.PageSize, page.TotalCount), isOpen && !reading.IsOnlyInRoom);
    }
}
