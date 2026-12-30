using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Letterheads.Persistence;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Commands.UpdateLetterhead;

/// <summary>
/// Changes the letterhead whole.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="letterheads">The shared rules of the letterheads.</param>
internal sealed class UpdateLetterheadHandler(OrganizationDbContext db, LetterheadService letterheads) : IRequestHandler<UpdateLetterheadCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateLetterheadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var letterhead = await db.Letterheads.FirstOrDefaultAsync(l => l.Id == request.Id, cancellationToken);
        if (letterhead is null)
        {
            return LetterheadService.NotFound();
        }

        if (Revisions.IsStale(request.Revision, Revisions.Of(db, letterhead)))
        {
            return Error.Concurrency();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            letterhead.Describe(request.Name, request.IsActive);
            letterhead.Print(request.Content);
            return await letterheads.CheckNameAsync(request.Name, letterhead.Id, cancellationToken) is { } taken
                ? taken
                : await letterheads.SaveAsync(letterhead, AuditActions.LetterheadUpdated, cancellationToken);
        });
    }
}
