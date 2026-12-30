using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;

/// <summary>
/// Adds the journal once nothing of it belongs to another.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the journals.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateRegistrationJournalHandler(OrganizationDbContext db, RegistrationJournalDesk desk, IAuditLogger audit) : IRequestHandler<CreateRegistrationJournalCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateRegistrationJournalCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                var journal = new RegistrationJournal(request.Code, request.Name, request.Flow);
                request.Settings.ApplyTo(journal);
                if (await desk.CheckAsync(journal, isNew: true, ct) is { } refused)
                {
                    return refused;
                }

                db.RegistrationJournals.Add(journal);
                var saved = await desk.SaveAsync(journal, AuditActions.RegistrationJournalCreated, ct);
                return saved.IsSuccess ? journal.Id : saved.Error;
            },
            async (created, ct) => created.IsSuccess && await db.RegistrationJournals.AnyAsync(j => j.Id == created.Value, ct),
            cancellationToken));
    }
}
