using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Marks the appeals whose answer is signed as answered (scoped): as soon as the route of the document ends, and once more
/// with every round of the reminders, so an answer chosen at the very moment of the last signature is not missed. A refused
/// document ends its route too, but answers nothing.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Audits the change.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealAnswers(OrganizationDbContext db, AppealDesk desk, TimeProvider timeProvider)
{
    /// <summary>
    /// The most appeals of one pass; the next round takes the rest.
    /// </summary>
    private const int BatchSize = 200;

    /// <summary>
    /// Settles the appeals a document answers.
    /// </summary>
    /// <param name="documentId">The document, or <see langword="null"/> for every one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many appeals are answered now.</returns>
    public async Task<int> SettleAsync(Guid? documentId, CancellationToken cancellationToken)
    {
        // A refusal sets the moment the route ended as well, so the state decides (review R9-E01).
        var answers = db.Documents.Where(static d => d.CompletedAt != null
            && (d.Status == DocumentStatus.Signed
                || d.Status == DocumentStatus.Approved
                || d.ArchivedFrom == DocumentStatus.Signed
                || d.ArchivedFrom == DocumentStatus.Approved));
        var appeals = await db.Appeals
            .Where(a => a.State == AppealState.Registered || a.State == AppealState.InWork || a.State == AppealState.Extended)
            .Where(a => a.AnswerDocumentId != null && (documentId == null || a.AnswerDocumentId == documentId))
            .Where(a => answers.Any(d => d.Id == a.AnswerDocumentId))
            .OrderBy(static a => a.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        if (appeals.Count == 0)
        {
            return 0;
        }

        var ids = appeals.Select(static a => a.AnswerDocumentId!.Value).Distinct().ToList();
        var completed = await answers.AsNoTracking()
            .IgnoreAutoIncludes()
            .Where(d => ids.Contains(d.Id))
            .ToDictionaryAsync(static d => d.Id, static d => d.CompletedAt!.Value, cancellationToken);
        var moment = timeProvider.GetUtcNow();
        var answered = 0;
        foreach (var appeal in appeals)
        {
            if (completed.TryGetValue(appeal.AnswerDocumentId!.Value, out var at) && appeal.CompleteAnswer(at, moment))
            {
                desk.Record(AuditActions.AppealAnswered, appeal);
                answered++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return answered;
    }
}
