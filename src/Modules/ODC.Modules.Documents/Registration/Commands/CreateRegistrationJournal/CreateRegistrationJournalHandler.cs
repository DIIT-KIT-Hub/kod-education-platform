using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;

/// <summary>
/// Adds the journal once nothing of it belongs to another.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the journals.</param>
internal sealed class CreateRegistrationJournalHandler(OrganizationDbContext db, RegistrationJournalDesk desk) : IRequestHandler<CreateRegistrationJournalCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateRegistrationJournalCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var journal = new RegistrationJournal(request.Code, request.Name, request.Flow);
            request.Settings.ApplyTo(journal);
            if (await desk.CheckAsync(journal, isNew: true, cancellationToken) is { } refused)
            {
                return refused;
            }

            db.RegistrationJournals.Add(journal);
            var saved = await desk.SaveAsync(journal, AuditActions.RegistrationJournalCreated, cancellationToken);
            return saved.IsSuccess ? journal.Id : saved.Error;
        });
    }
}
