using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Persistence;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;

/// <summary>
/// Adds the link. A document the user does not see answers like one that does not exist.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="links">The rules of the links.</param>
/// <param name="desk">Who sees a document.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AddDocumentLinkHandler(OrganizationDbContext db, DocumentLinkDesk links, DocumentService desk, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<AddDocumentLinkCommand, Result<Guid>>
{
    /// <summary>
    /// The error code of a link two documents have already.
    /// </summary>
    public const string ExistsErrorCode = "document_link_exists";

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(AddDocumentLinkCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await links.FindToChangeAsync(request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var target = await desk.IsVisibleAsync(request.ToId, cancellationToken)
            ? await db.Documents.AsNoTracking().Where(d => d.Id == request.ToId).Select(static d => new { d.RegistrationNumber, d.AnnulledAt }).FirstOrDefaultAsync(cancellationToken)
            : null;
        if (target is null)
        {
            return DocumentService.NotFound();
        }

        if (request.Kind == DocumentLinkKind.Annuls)
        {
            return Error.Validation(Texts.T("Такий зв'язок створює лише кабінет, коли сторони підписали акт про анулювання."));
        }

        if (request.Kind == DocumentLinkKind.Replaces && target.AnnulledAt is not null)
        {
            return Error.Conflict(Texts.T("Анульований документ не можна замінити: він уже не чинний."));
        }

        var document = found.Value;
        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                await CountLimits.LockAsync(db, DocumentLinkDesk.LimitLock, document.Id, ct);
                var link = new DocumentLink(document.Id, request.ToId, request.Kind, timeProvider.GetUtcNow());

                // The same link the other way round says the same of related documents and contradicts itself of the others.
                // The refusal tells nothing new: the user sees both documents.
                if (await db.DocumentLinks.AnyAsync(
                    l => l.Kind == link.Kind && ((l.FromId == link.FromId && l.ToId == link.ToId) || (l.FromId == link.ToId && l.ToId == link.FromId)),
                    ct))
                {
                    return Exists();
                }

                if (await db.DocumentLinks.CountAsync(l => l.FromId == link.FromId, ct) >= DocumentLink.MaxPerDocument)
                {
                    return Error.Validation(Texts.T("Документ може мати не більше {0} зв'язків.", DocumentLink.MaxPerDocument));
                }

                db.DocumentLinks.Add(link);
                await LetterheadFiles.FollowLinkAsync(db, link, ct);
                audit.Add(AuditActions.DocumentLinked, nameof(Document), document.Id.ToString(), $"{document.NumberInTrail}: {link.Kind} → {target.RegistrationNumber ?? Document.NoNumber}");
                try
                {
                    await db.SaveChangesAsync(ct);
                    return link.Id;
                }
                catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, DocumentLinkConfiguration.UniqueIndex))
                {
                    return Exists();
                }
            },
            async (created, ct) => created.IsSuccess && await db.DocumentLinks.AnyAsync(l => l.Id == created.Value, ct),
            cancellationToken));
    }

    /// <summary>
    /// The refusal of a link two documents have already.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Exists() => Error.Conflict(Texts.T("Ці документи вже пов'язані так."), ExistsErrorCode);
}
