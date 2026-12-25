using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.PrepareDestructionAct;

/// <summary>
/// Prepares the act; its cases can be put into no other one until it is refused or cancelled.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="acts">The shared rules of the acts.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class PrepareDestructionActHandler(OrganizationDbContext db, CaseFileDesk desk, DestructionActDesk acts, ICurrentUser currentUser, TimeProvider time)
    : IRequestHandler<PrepareDestructionActCommand, Result<Guid>>
{
    /// <summary>
    /// How many times a number another act took meanwhile is chosen again.
    /// </summary>
    private const int MaxAttempts = 3;

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(PrepareDestructionActCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var ids = request.CaseFileIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return Error.Validation(Texts.T("Виберіть справи, строк зберігання яких минув."));
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await PrepareAsync(ids, request.Note, me, cancellationToken);
                }
                catch (DbUpdateException exception) when (attempt < MaxAttempts && DatabaseErrors.IsUniqueViolation(exception, DestructionConfiguration.NumberIndex))
                {
                    db.DiscardChanges();
                }
            }
        });
    }

    /// <summary>
    /// Prepares the act once.
    /// </summary>
    /// <param name="ids">The cases.</param>
    /// <param name="note">The note.</param>
    /// <param name="me">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The act, or the refusal.</returns>
    private async Task<Result<Guid>> PrepareAsync(List<Guid> ids, string? note, Guid me, CancellationToken cancellationToken)
    {
        var scope = await desk.GetKeepScopeAsync(cancellationToken);
        var cases = await db.CaseFiles.Where(c => ids.Contains(c.Id)).OrderBy(static c => c.Year).ThenBy(static c => c.Index).ToListAsync(cancellationToken);
        if (cases.Count != ids.Count || !cases.TrueForAll(c => scope.Contains(c.OrganizationUnitId)))
        {
            return CaseFileDesk.NotFound();
        }

        if (await acts.CheckCasesAsync(ids, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var today = desk.Today;
        var last = await db.DestructionActs.Where(a => a.Year == today.Year).MaxAsync(static a => (int?)a.Number, cancellationToken) ?? 0;
        var act = new DestructionAct(today.Year, last + 1, note, me, time.GetUtcNow());
        foreach (var caseFile in cases)
        {
            caseFile.PutInto(act.Id, today);
            act.Add(caseFile);
        }

        db.DestructionActs.Add(act);
        acts.Record(AuditActions.DestructionActPrepared, act, string.Join(", ", cases.Select(static c => c.Name)));
        await db.SaveChangesAsync(cancellationToken);
        return act.Id;
    }
}
