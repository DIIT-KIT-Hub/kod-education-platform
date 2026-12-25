using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Letterheads.Persistence;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Commands.DeleteLetterhead;

/// <summary>
/// Deletes the letterhead unless a type prints on it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="letterheads">The shared rules of the letterheads.</param>
internal sealed class DeleteLetterheadHandler(OrganizationDbContext db, LetterheadService letterheads) : IRequestHandler<DeleteLetterheadCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteLetterheadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var letterhead = await db.Letterheads.FirstOrDefaultAsync(l => l.Id == request.Id, cancellationToken);
        if (letterhead is null)
        {
            return LetterheadService.NotFound();
        }

        if (await letterheads.IsUsedAsync(letterhead.Id, cancellationToken))
        {
            return LetterheadService.InUse();
        }

        db.Letterheads.Remove(letterhead);
        return await letterheads.SaveAsync(letterhead, AuditActions.LetterheadDeleted, cancellationToken);
    }
}
