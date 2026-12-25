using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Persistence;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Links.Commands.RemoveDocumentLink;

/// <summary>
/// Removes the link; one another document made to this is that document's to remove.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="links">The rules of the links.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RemoveDocumentLinkHandler(OrganizationDbContext db, DocumentLinkDesk links, IAuditLogger audit) : IRequestHandler<RemoveDocumentLinkCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveDocumentLinkCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await links.FindToChangeAsync(request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var link = await db.DocumentLinks.FirstOrDefaultAsync(l => l.Id == request.LinkId && l.FromId == request.DocumentId, cancellationToken);
        if (link is null)
        {
            return Error.NotFound(Texts.T("Зв'язок не знайдено."));
        }

        var document = found.Value;
        var target = await db.Documents.AsNoTracking().Where(d => d.Id == link.ToId).Select(static d => d.RegistrationNumber).FirstOrDefaultAsync(cancellationToken);
        return await DomainErrors.RunGuardedAsync(async () =>
        {
            db.DocumentLinks.Remove(link);
            await LetterheadFiles.FollowLinkAsync(db, link, cancellationToken);
            audit.Add(AuditActions.DocumentUnlinked, nameof(Document), document.Id.ToString(), $"{document.NumberInTrail}: {link.Kind} → {target ?? Document.NoNumber}");
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
