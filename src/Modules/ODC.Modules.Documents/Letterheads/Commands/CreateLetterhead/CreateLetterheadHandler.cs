using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Persistence;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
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
internal sealed class CreateLetterheadHandler(OrganizationDbContext db, LetterheadService letterheads) : IRequestHandler<CreateLetterheadCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateLetterheadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var letterhead = new Letterhead(request.Name, request.Content);
            if (await db.Letterheads.CountAsync(cancellationToken) >= Letterhead.MaxLetterheads)
            {
                return Error.Validation(Texts.T("В організації вже {0} бланків. Видаліть непотрібні, щоб додати новий.", Letterhead.MaxLetterheads), LetterheadService.LimitErrorCode);
            }

            if (await letterheads.CheckNameAsync(request.Name, null, cancellationToken) is { } taken)
            {
                return taken;
            }

            db.Letterheads.Add(letterhead);
            var saved = await letterheads.SaveAsync(letterhead, AuditActions.LetterheadCreated, cancellationToken);
            return saved.IsSuccess ? letterhead.Id : saved.Error;
        });
    }
}
