using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.NoteDisagreements;

/// <summary>
/// Saves the note. Unlike the terms it may change while the document is on its route: the parties disagree exactly then, and
/// the note is no part of what they sign. Whoever is not shown the card is told there is none.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="visibility">Which documents the user sees and how.</param>
/// <param name="desk">Who sees a document.</param>
/// <param name="contracts">Who writes the note.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class NoteDisagreementsHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentVisibility visibility,
    DocumentService desk,
    ContractDesk contracts,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<NoteDisagreementsCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(NoteDisagreementsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var id = request.Id;
        var document = await db.Documents.AsNoTracking()
            .IgnoreAutoIncludes()
            .Include(static d => d.DocumentType)
            .Include(static d => d.SentVersion)
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (visibility.IsGuest
            || !ContractDesk.HasCard(document)
            || await visibility.FindShownVersionAsync(document, cancellationToken) is not null
            || await db.ContractTerms.FirstOrDefaultAsync(t => t.DocumentId == id, cancellationToken) is not { } terms)
        {
            return ContractDesk.NoCard();
        }

        if (!await contracts.CanNoteAsync(document, terms, cancellationToken))
        {
            return terms.Closure is null ? Error.Forbidden() : ContractDesk.Refuse(document, terms);
        }

        if (terms.ChangedAt != request.ShownChangedAt)
        {
            return ContractDesk.Changed();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            if (terms.NoteDisagreements(request.Note, timeProvider.GetUtcNow(), me) is not { } change)
            {
                return Result.Success();
            }

            // Like the terms, a card that is still prepared keeps no record of its changes.
            if (document.IsCompleted)
            {
                db.ContractTermChanges.Add(change);
            }

            audit.Add(AuditActions.ContractDisagreementNoteChanged, nameof(Document), id.ToString(), document.RegistrationNumber);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (DbUpdateConcurrencyException)
            {
                db.DiscardChanges();
                audit.Discard();
                return ContractDesk.Changed();
            }
        });
    }
}
