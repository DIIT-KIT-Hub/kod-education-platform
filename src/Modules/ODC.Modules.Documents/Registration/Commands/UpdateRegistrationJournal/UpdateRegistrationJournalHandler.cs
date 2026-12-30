using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.UpdateRegistrationJournal;

/// <summary>
/// Changes the journal once nothing of it belongs to another.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the journals.</param>
internal sealed class UpdateRegistrationJournalHandler(OrganizationDbContext db, RegistrationJournalDesk desk) : IRequestHandler<UpdateRegistrationJournalCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateRegistrationJournalCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var journal = await db.RegistrationJournals.Include(static j => j.Units).FirstOrDefaultAsync(j => j.Id == request.Id, cancellationToken);
        if (journal is null)
        {
            return RegistrationJournalDesk.NotFound();
        }

        if (Revisions.IsStale(request.Revision, Revisions.Of(db, journal)))
        {
            return Error.Concurrency();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            journal.Rename(request.Name);
            request.Settings.ApplyTo(journal);
            return await desk.CheckAsync(journal, isNew: false, cancellationToken) is { } refused
                ? refused
                : await desk.SaveAsync(journal, AuditActions.RegistrationJournalUpdated, cancellationToken);
        });
    }
}
