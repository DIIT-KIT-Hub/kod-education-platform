using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Persistence;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Commands.CreateLetterhead;

/// <summary>
/// Adds the letterhead while there is room for one more and its name is free.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="letterheads">The shared rules of the letterheads.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateLetterheadHandler(OrganizationDbContext db, LetterheadService letterheads, IAuditLogger audit) : IRequestHandler<CreateLetterheadCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateLetterheadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                var letterhead = new Letterhead(request.Name, request.Content);
                await CountLimits.LockAsync(db, "letterheads", null, ct);
                if (await db.Letterheads.CountAsync(ct) >= Letterhead.MaxLetterheads)
                {
                    return Error.Validation(Texts.T("В організації вже {0} бланків. Видаліть непотрібні, щоб додати новий.", Letterhead.MaxLetterheads), LetterheadService.LimitErrorCode);
                }

                if (await letterheads.CheckNameAsync(request.Name, null, ct) is { } taken)
                {
                    return taken;
                }

                db.Letterheads.Add(letterhead);
                var saved = await letterheads.SaveAsync(letterhead, AuditActions.LetterheadCreated, ct);
                return saved.IsSuccess ? letterhead.Id : saved.Error;
            },
            async (created, ct) => created.IsSuccess && await db.Letterheads.AnyAsync(l => l.Id == created.Value, ct),
            cancellationToken));
    }
}
