using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.DeleteRegistrationJournal;

/// <summary>
/// Deletes the journal unless it holds a document or a type names it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the journals.</param>
internal sealed class DeleteRegistrationJournalHandler(OrganizationDbContext db, RegistrationJournalDesk desk) : IRequestHandler<DeleteRegistrationJournalCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteRegistrationJournalCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var journal = await db.RegistrationJournals.Include(static j => j.Units).FirstOrDefaultAsync(j => j.Id == request.Id, cancellationToken);
        if (journal is null)
        {
            return RegistrationJournalDesk.NotFound();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            journal.EnsureDeletable();
            if (await db.DocumentRegistrations.AnyAsync(r => r.JournalId == journal.Id, cancellationToken)
                || await db.DocumentTypes.AnyAsync(t => t.JournalId == journal.Id, cancellationToken))
            {
                return RegistrationJournalDesk.InUse();
            }

            db.RegistrationJournals.Remove(journal);
            return await desk.SaveAsync(journal, AuditActions.RegistrationJournalDeleted, cancellationToken);
        });
    }
}
