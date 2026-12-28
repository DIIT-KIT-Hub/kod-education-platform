using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Persistence;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.RegisterDocument;

/// <summary>
/// Registers a document of the registrar's organizations with its annexes, in one transaction with the counter of the
/// journal.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="documents">Who sees a document.</param>
/// <param name="desk">Whose documents the user registers, the journal and the correspondent.</param>
/// <param name="registrar">Gives the index.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RegisterDocumentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService documents,
    RegistrationDesk desk,
    JournalRegistrar registrar,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<RegisterDocumentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RegisterDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await documents.FindPackageAsync(db.Documents, request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        var document = package.Main;
        if (!(await desk.GetScopeAsync(cancellationToken)).Contains(document.OrganizationUnitId))
        {
            return Error.Forbidden();
        }

        var chosen = await desk.FindJournalAsync(request.JournalId, document.OrganizationUnitId, document.Flow == DocumentFlow.Incoming, cancellationToken);
        if (!chosen.IsSuccess)
        {
            return chosen.Error;
        }

        var journal = chosen.Value;
        var completed = await desk.CompleteAsync(request.Facts, current: null, cancellationToken);
        if (!completed.IsSuccess)
        {
            return completed.Error;
        }

        var facts = completed.Value;
        if (journal.Flow == DocumentFlow.Incoming && await desk.FindDuplicateAsync(facts, document.Id, cancellationToken) is { } duplicate)
        {
            return RegistrationDesk.Duplicate(duplicate);
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            try
            {
                return await SaveAsync(package, journal, facts, request.AnswersDocumentId, me, cancellationToken) is { } refused
                    ? refused
                    : Result.Success();
            }
            catch (DbUpdateException exception) when (RegistrationDesk.IsDuplicate(exception))
            {
                db.DiscardChanges();
                audit.Discard();
                return await desk.FindDuplicateAsync(facts, document.Id, cancellationToken) is { } faster
                    ? RegistrationDesk.Duplicate(faster)
                    : throw new DbUpdateConcurrencyException("The earlier registration changed meanwhile.", exception);
            }
        });
    }

    /// <summary>
    /// Links the answer, registers and saves; one interrupted, or one whose index another document took meanwhile, answers 409
    /// <c>concurrency</c>: the counter went back with the transaction.
    /// </summary>
    /// <param name="package">The document with its annexes.</param>
    /// <param name="journal">The journal.</param>
    /// <param name="facts">What the registrar wrote.</param>
    /// <param name="answeredId">The document it answers, if any.</param>
    /// <param name="registrarId">The registrar.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> SaveAsync(DocumentPackage package, RegistrationJournal journal, RegistrationFacts facts, Guid? answeredId, Guid registrarId, CancellationToken cancellationToken)
    {
        var began = false;
        try
        {
            return await ModelRules.InTransactionAsync<Error?>(
                db,
                async ct =>
                {
                    if (began)
                    {
                        throw new DbUpdateConcurrencyException("The save was interrupted; the document has to be read again.");
                    }

                    began = true;
                    if (answeredId is { } answered && await LinkAnswerAsync(package.Main, journal, answered, ct) is { } refused)
                    {
                        return refused;
                    }

                    _ = await registrar.RegisterAsync(package, journal, facts, registrarId, ct);
                    await db.SaveChangesAsync(ct);
                    return null;
                },
                cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, DocumentConfiguration.NumberIndex))
        {
            throw new DbUpdateConcurrencyException("Another document took the number meanwhile.", exception);
        }
    }

    /// <summary>
    /// Links an outgoing document with the incoming one it answers, which the registrar has to see, in the transaction that
    /// saves the link.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="journal">The journal it is registered in.</param>
    /// <param name="answeredId">The document it answers.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> LinkAnswerAsync(Document document, RegistrationJournal journal, Guid answeredId, CancellationToken cancellationToken)
    {
        var answered = await documents.IsVisibleAsync(answeredId, cancellationToken)
            ? await db.Documents.AsNoTracking().Where(d => d.Id == answeredId).Select(static d => new { d.Flow, d.RegistrationNumber }).FirstOrDefaultAsync(cancellationToken)
            : null;
        if (answered is null)
        {
            return DocumentService.NotFound();
        }

        if (journal.Flow != DocumentFlow.Outgoing || answered.Flow != DocumentFlow.Incoming)
        {
            return Error.Validation(Texts.T("Відповіддю на вхідний документ може бути лише вихідний."));
        }

        await CountLimits.LockAsync(db, DocumentLinkDesk.LimitLock, document.Id, cancellationToken);
        var links = await db.DocumentLinks.AsNoTracking().Where(l => l.FromId == document.Id).Select(static l => new { l.ToId, l.Kind }).ToListAsync(cancellationToken);
        if (links.Exists(l => l.ToId == answeredId && l.Kind == DocumentLinkKind.AnswerTo))
        {
            return null;
        }

        if (links.Count >= DocumentLink.MaxPerDocument)
        {
            return Error.Validation(Texts.T("Документ може мати не більше {0} зв'язків.", DocumentLink.MaxPerDocument));
        }

        db.DocumentLinks.Add(new DocumentLink(document.Id, answeredId, DocumentLinkKind.AnswerTo, timeProvider.GetUtcNow()));
        audit.Add(AuditActions.DocumentLinked, nameof(Document), document.Id.ToString(), $"{document.NumberInTrail}: {DocumentLinkKind.AnswerTo} → {answered.RegistrationNumber ?? Document.NoNumber}");
        return null;
    }
}
