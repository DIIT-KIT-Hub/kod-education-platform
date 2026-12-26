using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// Closes a contract, terminated early or carried out (scoped): one step both commands share.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Who sees a document.</param>
/// <param name="contracts">Who closes a contract.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ContractClosing(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService desk,
    ContractDesk contracts,
    IAuditLogger audit,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Closes the contract of a document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="closure">How.</param>
    /// <param name="day">On which day.</param>
    /// <param name="reason">Why.</param>
    /// <param name="shown">When the card the user was shown had been changed last.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<Result> CloseAsync(Guid id, ContractClosure closure, DateOnly day, string? reason, DateTimeOffset shown, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.DocumentType).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (!ContractDesk.HasCard(document) || await db.ContractTerms.FirstOrDefaultAsync(t => t.DocumentId == id, cancellationToken) is not { } terms)
        {
            return ContractDesk.NoCard();
        }

        if (!(await contracts.GetRightsAsync(document, terms, cancellationToken)).CanClose)
        {
            return ContractDesk.Refuse(document, terms);
        }

        if (terms.ChangedAt != shown)
        {
            return ContractDesk.Changed();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            terms.Close(closure, day, reason, me, contracts.Today, timeProvider.GetUtcNow());
            audit.Add(
                closure == ContractClosure.Terminated ? AuditActions.ContractTerminated : AuditActions.ContractCompleted,
                nameof(Document),
                id.ToString(),
                document.RegistrationNumber);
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
