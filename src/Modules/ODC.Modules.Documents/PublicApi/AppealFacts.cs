using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// The Documents module's answers about citizens' appeals to other modules (the notifications).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (whose roles manage appeals).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealFacts(OrganizationDbContext db, Catalog catalog, TimeProvider timeProvider) : IAppealFacts
{
    /// <summary>
    /// The most keepers told of an appeal whose registrar is gone.
    /// </summary>
    private const int MaxManagers = 20;

    /// <inheritdoc />
    public async Task<AppealFactsDto?> GetAsync(Guid appealId, CancellationToken cancellationToken)
    {
        var appeal = await db.Appeals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == appealId, cancellationToken);
        if (appeal is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var executorId = appeal.ExecutorId;
        if (executorId is not null && !await db.Members.AnyAsync(m => m.Id == executorId && m.IsActive && m.Positions.Any(), cancellationToken))
        {
            executorId = null;
        }

        var substitutes = executorId is { } executor
            ? await ActiveAbsences.On(db, DeadlineRules.DayOf(now))
                .Where(a => a.MemberId == executor)
                .Select(static a => new DocumentSubstituteDto(a.MemberId, a.SubstituteId))
                .ToListAsync(cancellationToken)
            : [];
        return new AppealFactsDto(
            appeal.Index,
            appeal.Subject,
            appeal.IsOpen,
            appeal.IsOverdue(now),
            appeal.DueOn,
            appeal.IsOpen ? appeal.ReturnBy : null,
            appeal is { State: AppealState.Registered, ReturnPlanned: null } && appeal.Kind != AppealKind.InformationRequest
                ? appeal.ReceivedOn.AddDays(AppealDeadlines.RedirectDays)
                : null,
            appeal.IsExtendable && appeal.LastNoticeDay >= DeadlineRules.DayOf(now) ? appeal.LastNoticeDay : null,
            executorId,
            await GetManagersAsync(appeal.RegistrationUnitId, [appeal.RegisteredById, appeal.AssignedById ?? appeal.RegisteredById], cancellationToken),
            substitutes);
    }

    /// <summary>
    /// Who watches over an appeal: of the people who registered and assigned it those who still keep the appeals of its unit,
    /// else everybody who does. Somebody who moved to another unit reads this appeal no longer (review R2-E04).
    /// </summary>
    /// <param name="unitId">The unit that registered the appeal.</param>
    /// <param name="known">Who registered and assigned it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private async Task<IReadOnlyList<Guid>> GetManagersAsync(Guid unitId, IReadOnlyList<Guid> known, CancellationToken cancellationToken)
    {
        // The unit with everything above it: a permission reaches down from the unit of the position.
        var units = OrganizationTree.PathTo((await UnitHierarchy.LoadAsync(db, catalog, cancellationToken)).Parents, unitId).ToHashSet();
        var positions = (await PermissionPosition.FindAsync(db, catalog, Permissions.Appeals.Manage, cancellationToken)).Where(p => units.Contains(p.UnitId)).ToList();
        List<Guid> told = [.. known.Distinct().Where(id => positions.Exists(p => p.UserId == id))];
        return told.Count > 0 ? told : PermissionPosition.Choose(positions, MaxManagers);
    }
}
