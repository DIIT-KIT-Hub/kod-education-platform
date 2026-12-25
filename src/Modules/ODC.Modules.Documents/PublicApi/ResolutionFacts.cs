using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// The Documents module's answers about resolutions to other modules (the notifications).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="calendars">Reads the working days.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ResolutionFacts(OrganizationDbContext db, WorkCalendars calendars, TimeProvider timeProvider) : IResolutionFacts
{
    /// <inheritdoc />
    public async Task<ResolutionFactsDto?> GetAsync(Guid resolutionId, CancellationToken cancellationToken)
    {
        var resolution = await db.Resolutions.AsNoTracking().Include(static r => r.Assignees).FirstOrDefaultAsync(r => r.Id == resolutionId, cancellationToken);
        if (resolution is null)
        {
            return null;
        }

        var documentId = resolution.DocumentId;
        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == documentId)
            .Select(static d => new { d.RegistrationNumber, Title = d.SentVersion != null ? d.SentVersion.Title : d.Title, IsOpen = d.SubmittedAt != null })
            .FirstOrDefaultAsync(cancellationToken);
        if (document is null)
        {
            return null;
        }

        var author = resolution.AuthorId;
        var isActive = resolution.State == ResolutionState.Active && document.IsOpen;
        List<Guid> waiting = isActive ? [.. resolution.Assignees.Where(static a => a.IsAwaited).Select(static a => a.UserId)] : [];
        var today = DeadlineRules.DayOf(timeProvider.GetUtcNow());
        var substitutes = await ActiveAbsences.On(db, today)
            .Where(a => waiting.Contains(a.MemberId))
            .Select(static a => new DocumentSubstituteDto(a.MemberId, a.SubstituteId))
            .ToListAsync(cancellationToken);
        return new ResolutionFactsDto(
            documentId,
            document.RegistrationNumber,
            document.Title,
            author,
            await db.Members.AsNoTracking().AnyAsync(m => m.Id == author && m.IsActive && m.Positions.Any(), cancellationToken),
            resolution.DueOn,
            isActive,
            resolution.IsControlled,
            waiting,
            isActive ? [.. resolution.Assignees.Where(static a => a.State == ResolutionPartState.Reported).Select(static a => a.UserId)] : [],
            [.. resolution.Assignees.Select(static a => a.UserId)],
            resolution.Responsible.UserId,
            substitutes,
            ResolutionDays.Of(resolution, today, await calendars.GetAsync(cancellationToken)));
    }

    /// <inheritdoc />
    public Task<string?> GetDueReasonAsync(Guid resolutionId, Guid changeId, CancellationToken cancellationToken)
        => db.ResolutionDueChanges.AsNoTracking()
            .Where(c => c.Id == changeId && c.ResolutionId == resolutionId)
            .Select(static c => (string?)c.Reason)
            .FirstOrDefaultAsync(cancellationToken);
}
