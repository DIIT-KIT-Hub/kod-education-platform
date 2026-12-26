using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.GetDocumentAcquaintance;

/// <summary>
/// Reads the person's own places; whoever keeps the rounds gets all of them with their numbers.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="documents">Who sees a document.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
internal sealed class GetDocumentAcquaintanceHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService documents, AcquaintanceDesk desk)
    : IRequestHandler<GetDocumentAcquaintanceQuery, Result<DocumentAcquaintanceDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentAcquaintanceDto>> HandleAsync(GetDocumentAcquaintanceQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await documents.IsVisibleAsync(request.DocumentId, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(d => d.Id == request.DocumentId, cancellationToken);
        if (document is null)
        {
            return DocumentService.NotFound();
        }

        // An annex is read with its main document, where the rounds are.
        if (document.IsAnnex)
        {
            return new DocumentAcquaintanceDto(false, false, [], []);
        }

        var me = currentUser.Id;
        var rounds = db.AcquaintanceRounds;
        var members = db.Members;
        var mine = await db.AcquaintanceEntries.AsNoTracking()
            .Where(e => e.DocumentId == request.DocumentId && e.MemberId == me)
            .Join(rounds, static e => e.RoundId, static r => r.Id, static (e, r) => new { Entry = e, Round = r })
            .OrderByDescending(static p => p.Round.StartedAt)
            .ThenByDescending(static p => p.Round.Id)
            .Select(p => new MyAcquaintanceDto(
                p.Round.Id,
                p.Round.State,
                members.Where(m => m.Id == p.Round.StartedById).Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName, m.PhotoId)).First(),
                p.Round.StartedAt,
                p.Round.DueAt,
                p.Round.Note,
                p.Round.RequiresSignature,
                p.Entry.AcknowledgedAt))
            .ToListAsync(cancellationToken);

        var canKeep = await desk.MayKeepAsync(document, cancellationToken);
        IReadOnlyList<AcquaintanceRoundDto> all = canKeep ? await AcquaintanceRounds.Of(db, request.DocumentId).AsNoTracking().ToListAsync(cancellationToken) : [];
        var isCompleted = document.Status is DocumentStatus.Signed or DocumentStatus.Approved;
        return new DocumentAcquaintanceDto(canKeep && isCompleted, canKeep, mine, all);
    }
}
