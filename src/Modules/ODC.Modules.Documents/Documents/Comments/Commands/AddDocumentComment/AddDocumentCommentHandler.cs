using ODC.Modules.Documents.Documents.Comments.Domain;
using ODC.Modules.Documents.Documents.Comments.Persistence;
using ODC.Modules.Documents.Documents.Comments.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Commands.AddDocumentComment;

/// <summary>
/// Adds the comment (the comment itself tells that it was posted).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">Who sees the document.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class AddDocumentCommentHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentAccess access, IAuditLogger audit)
    : IRequestHandler<AddDocumentCommentCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(AddDocumentCommentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (await access.FindAsync(request.DocumentId, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        var document = reading.Document;
        if (!DocumentCommentDesk.IsOpen(document))
        {
            return DocumentCommentDesk.Closed();
        }

        if (reading.IsOnlyInRoom)
        {
            return DocumentCommentDesk.ReadingOnly();
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var comment = new DocumentComment(document.Id, me, request.Body);
            db.DocumentComments.Add(comment);
            audit.Add(AuditActions.DocumentCommentAdded, nameof(Document), document.Id.ToString(), document.NumberInTrail);
            await db.SaveChangesAsync(cancellationToken);
            return comment.Id;
        });
    }
}
