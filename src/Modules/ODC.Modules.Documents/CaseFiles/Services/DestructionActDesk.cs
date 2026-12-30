using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The shared rules of the acts of destruction (scoped): who sees an act, in which capacity they act on it, and that nothing
/// forbids to destroy its cases. An act is one's own to work with only when the permission reaches every case it names.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Where the user keeps cases and decides on their destruction.</param>
/// <param name="holds">The legal holds.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DestructionActDesk(OrganizationDbContext db, CaseFileDesk desk, LegalHolds holds, IAuditLogger audit)
{
    /// <summary>
    /// The error code of an act whose cases are not what they were when it was prepared.
    /// </summary>
    public const string ChangedCode = "destruction_act_changed";

    /// <summary>
    /// The error of an act that does not exist or is not the user's to see.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Акт про знищення не знайдено."));

    /// <summary>
    /// Whether a scope reaches every case of an act.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="act">The act with its cases.</param>
    /// <returns>Whether it does.</returns>
    public static bool Covers(AdministrationScope scope, DestructionAct act)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(act);
        return act.Cases.Count > 0 && act.Cases.All(c => scope.Contains(c.OrganizationUnitId));
    }

    /// <summary>
    /// The acts the user works with, as whoever keeps the cases or decides on their destruction.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The acts.</returns>
    public async Task<IQueryable<DestructionAct>> GetVisibleAsync(CancellationToken cancellationToken)
    {
        var keeps = await desk.GetKeepScopeAsync(cancellationToken);
        var destroys = await desk.GetDestroyScopeAsync(cancellationToken);
        if (keeps.Units is null || destroys.Units is null)
        {
            return db.DestructionActs;
        }

        var kept = keeps.Units.ToList();
        var destroyed = destroys.Units.ToList();
        return db.DestructionActs.Where(a => a.Cases.Any()
            && (a.Cases.All(c => kept.Contains(c.OrganizationUnitId)) || a.Cases.All(c => destroyed.Contains(c.OrganizationUnitId))));
    }

    /// <summary>
    /// Finds an act for a change.
    /// </summary>
    /// <param name="id">The act.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The act with its cases (tracked), or 404.</returns>
    public async Task<Result<DestructionAct>> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var visible = await GetVisibleAsync(cancellationToken);
        return await visible.Include(static a => a.Cases).FirstOrDefaultAsync(a => a.Id == id, cancellationToken) is { } act ? act : NotFound();
    }

    /// <summary>
    /// Whether the user acts on an act in one of the two capacities of its approvers.
    /// </summary>
    /// <param name="act">The act with its cases.</param>
    /// <param name="approver">The capacity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they do.</returns>
    public async Task<bool> MayActAsync(DestructionAct act, DestructionApprover approver, CancellationToken cancellationToken)
        => Covers(approver == DestructionApprover.Expert ? await desk.GetKeepScopeAsync(cancellationToken) : await desk.GetDestroyScopeAsync(cancellationToken), act);

    /// <summary>
    /// Checks that nothing forbids to destroy cases: no legal hold on them or on their documents, no document whose work is
    /// not over, no contract still in force, no package lying in two cases, and as many documents as the case counts.
    /// </summary>
    /// <param name="caseIds">The cases.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckCasesAsync(IReadOnlyCollection<Guid> caseIds, CancellationToken cancellationToken)
    {
        if (await holds.FindRefusalAsync(caseIds, cancellationToken) is { } held)
        {
            return held;
        }

        if (await desk.FindUnfinishedAsync(caseIds, cancellationToken) is { } unfinished)
        {
            return CaseFileDesk.Unfinished(unfinished);
        }

        if (await desk.FindContractInForceAsync(caseIds, cancellationToken) is { } contract)
        {
            return CaseFileDesk.ContractInForce(contract);
        }

        var documents = db.Documents.AsNoTracking();
        var isSplit = await documents.AnyAsync(
            a => a.PackageId != null
                && documents.Any(m => m.Id == a.PackageId
                    && m.CaseFileId != a.CaseFileId
                    && ((a.CaseFileId != null && caseIds.Contains(a.CaseFileId.Value)) || (m.CaseFileId != null && caseIds.Contains(m.CaseFileId.Value)))),
            cancellationToken);
        var counted = await db.CaseFiles.AsNoTracking()
            .Where(c => caseIds.Contains(c.Id))
            .AllAsync(c => documents.Count(d => d.CaseFileId == c.Id) == c.DocumentCount, cancellationToken);
        return isSplit || !counted ? Changed() : null;
    }

    /// <summary>
    /// Takes the cases out of an act that was refused or cancelled, so another act may name them (saved by the caller).
    /// </summary>
    /// <param name="act">The act with its cases.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the cases are changed.</returns>
    public async Task FreeCasesAsync(DestructionAct act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var ids = act.Cases.Select(static c => c.CaseFileId).ToList();
        var cases = await db.CaseFiles.Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);
        cases.ForEach(c => c.TakeOut(act.Id));
    }

    /// <summary>
    /// Records an action on an act.
    /// </summary>
    /// <param name="action">The audit action code.</param>
    /// <param name="act">The act with its cases.</param>
    /// <param name="details">What follows its number in the details.</param>
    public void Record(string action, DestructionAct act, string? details = null)
    {
        ArgumentNullException.ThrowIfNull(act);
        audit.Add(action, nameof(DestructionAct), act.Id.ToString(), details is null ? $"№ {act.Name}" : $"№ {act.Name}: {details}");
    }

    /// <summary>
    /// The refusal of an act whose cases changed since it was prepared.
    /// </summary>
    /// <returns>The error.</returns>
    internal static Error Changed()
        => Error.Conflict(Texts.T("Склад справ змінився після підготовки акта. Скасуйте акт і підготуйте новий."), ChangedCode);
}
